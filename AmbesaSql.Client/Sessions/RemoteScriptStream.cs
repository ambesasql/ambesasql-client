using AmbesaSql.Client.Connections;
using AmbesaSql.Client.Results;
using AmbesaSql.Protocol.Framing;

namespace AmbesaSql.Client.Sessions;

/// <summary>
/// A script read by parts for the ADO.NET provider: the start of each statement, its blocks of rows
/// and its end, as they arrive. It asks for one more block with MORE when it hands one over, so it holds at most that one and the two of
/// the window; another call of the session first reads the rest into memory. A script does not admit CLOSE: leaving it
/// before its end reads and drops the rest (<see cref="DrainAsync"/>), and a session disposed in the middle of one closes its connection.
/// </summary>
internal sealed class RemoteScriptStream(ClientConnection connection, Request request, CancellationTokenRegistration cancelling) : IOpenStream
{
    private readonly Queue<ScriptPart> ReadAhead = new Queue<ScriptPart>();
    private StatementStart? Started;

    public bool HasEnded { get; private set; }

    /// <summary>The next part, or null after DONE.</summary>
    public async Task<ScriptPart?> NextPartAsync()
    {
        ScriptPart? part = ReadAhead.Count > 0 ? ReadAhead.Dequeue() : null;
        while(part is null && !HasEnded)
            part = await ReadPartAsync();
        return part;
    }

    public async Task ReadTheRestAsync()
    {
        while(!HasEnded)
        {
            ScriptPart? part = await ReadPartAsync();
            if(part is not null)
                ReadAhead.Enqueue(part);
        }
    }

    /// <summary>Reads and drops what remains, to leave the connection ready for the next call.</summary>
    public async Task DrainAsync()
    {
        ReadAhead.Clear();
        while(!HasEnded)
            await ReadPartAsync();
    }

    public Task<bool> EndBeforeReturningAsync() => Task.FromResult(HasEnded);

    /// <summary>CANCEL for the request: its statement in course gives 57014 and the rest of the script does not run.</summary>
    public void Cancel() => connection.CancelQuietly(request);

    private async Task<ScriptPart?> ReadPartAsync()
    {
        Message message = await connection.ReadAsync(request);
        ScriptPart? part = null;
        if(message.Type == MessageType.Statement)
        {
            Started = BodyJson.Read<StatementStart>(message.Body);
            if(Started.OutputNames is not null && Started.Columns is null)
                throw await connection.ViolationAsync(new ServerConnectionException(FailureException.PROTOCOL_VIOLATION,
                    $"The server sent the STATEMENT of statement {Started.Position}, which gives rows, without their columns."));
            part = ScriptPart.OfStart(Started);
        }
        else if(message.Type == MessageType.Rows)
        {
            await connection.SendAsync(request.MoreAsync);
            part = ScriptPart.OfRows(System.Text.Encoding.UTF8.GetString(message.Body.Span));
        }
        else if(message.Type == MessageType.StatementEnd)
            part = ScriptPart.OfEnd(RemoteResults.OfEnd(Started!, BodyJson.Read<StatementEnd>(message.Body))
                ?? throw await connection.ViolationAsync(RemoteErrors.UnknownSeverity()));
        else if(message.Type == MessageType.Done)
        {
            HasEnded = true;
            await cancelling.DisposeAsync();
        }
        else
            throw await connection.ViolationAsync(new ServerConnectionException(FailureException.PROTOCOL_VIOLATION, $"The server sent {message.Type} in the parts of a script."));
        return part;
    }
}

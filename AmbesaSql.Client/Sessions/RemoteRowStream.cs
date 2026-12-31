using AmbesaSql.Client.Connections;
using AmbesaSql.Client.Results;
using AmbesaSql.Protocol.Framing;

namespace AmbesaSql.Client.Sessions;

/// <summary>
/// The blocks of rows of the EXECUTE of a QueryJsonStreamAsync. It asks for one more with MORE when it hands one
/// over, so it holds at most that one and the two of the window; another call of the session first reads the rest of it into memory
/// (<see cref="ReadTheRestAsync"/>); leaving before the end sends CLOSE and waits for DONE (<see cref="CloseAsync"/>). The error of the
/// statement comes after the blocks that arrived before it, as locally.
/// </summary>
internal sealed class RemoteRowStream(ClientConnection connection, Request request, CancellationTokenRegistration cancelling) : IOpenStream
{
    private readonly Queue<string> ReadAhead = new Queue<string>();
    private SqlStatementError? Error;

    /// <summary>The naming policy of the keys of the rows, which STATEMENT carries before the first block.</summary>
    public string? OutputNames { get; private set; }

    public bool HasEnded { get; private set; }

    /// <summary>The next block, or null after the last one; the error of the statement once its blocks have been handed over.</summary>
    public async Task<string?> NextBlockAsync()
    {
        string? block = ReadAhead.Count > 0 ? ReadAhead.Dequeue() : null;
        while(block is null && !HasEnded)
        {
            Message message = await ReadAsync();
            if(message.Type == MessageType.Rows)
            {
                await connection.SendAsync(request.MoreAsync);
                block = RowsOf(message);
            }
        }
        if(block is null && Error is not null)
            throw Error.ToException();
        return block;
    }

    /// <summary>Everything that remains, into memory, before another call of the session runs on the connection.</summary>
    public async Task ReadTheRestAsync()
    {
        while(!HasEnded)
        {
            Message message = await ReadAsync();
            if(message.Type == MessageType.Rows)
            {
                await connection.SendAsync(request.MoreAsync);
                ReadAhead.Enqueue(RowsOf(message));
            }
        }
    }

    /// <summary>CLOSE, and the rest until DONE, which is dropped: the statement does not fail and an open transaction stays.</summary>
    public async Task CloseAsync()
    {
        ReadAhead.Clear();
        if(!HasEnded)
            await connection.SendAsync(request.CloseAsync);
        while(!HasEnded)
            await ReadAsync();
    }

    public async Task<bool> EndBeforeReturningAsync()
    {
        await CloseAsync();
        return true;
    }

    private async Task<Message> ReadAsync()
    {
        Message message = await connection.ReadAsync(request);
        if(message.Type == MessageType.Statement)
            OutputNames = BodyJson.Read<StatementStart>(message.Body).OutputNames;
        else if(message.Type == MessageType.StatementEnd && BodyJson.Read<StatementEnd>(message.Body).Error is StatementError sent)
            Error = RemoteErrors.Of(sent) ?? throw await connection.ViolationAsync(RemoteErrors.UnknownSeverity());
        else if(message.Type == MessageType.Done)
            await EndAsync();
        else if(message.Type != MessageType.Rows && message.Type != MessageType.StatementEnd)
            throw await connection.ViolationAsync(new ServerConnectionException(FailureException.PROTOCOL_VIOLATION, $"The server sent {message.Type} in the rows of a request."));
        return message;
    }

    private async Task EndAsync()
    {
        HasEnded = true;
        await cancelling.DisposeAsync();
    }

    private static string RowsOf(Message message) => System.Text.Encoding.UTF8.GetString(message.Body.Span);
}

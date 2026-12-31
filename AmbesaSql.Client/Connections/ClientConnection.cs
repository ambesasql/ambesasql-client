using System.Diagnostics.CodeAnalysis;
using AmbesaSql.Client.ConnectionStrings;
using AmbesaSql.Client.Results;
using AmbesaSql.Protocol.Framing;

namespace AmbesaSql.Client.Connections;

/// <summary>
/// One connection with the server, which is one session of its engine: TLS with the trust of the connection
/// string, SCRAM with the protocol library and the Application Name in HELLO, all within Timeout. Its errors are the exceptions of the
/// domain (<see cref="ConnectionErrors"/>), and a script gives the same results as ExecuteAsync locally (<see cref="RemoteResults"/>).
/// A cancelled token sends CANCEL for the request in course, whose answer still arrives.
/// </summary>
internal sealed class ClientConnection : IAsyncDisposable
{
    private readonly SessionConnection Protocol;

    private ClientConnection(SessionConnection protocol, string? database, bool readOnly)
    {
        Protocol = protocol;
        Database = database;
        IsReadOnly = readOnly;
    }

    /// <summary>The database of its HELLO, by which the pool keeps the free connections apart.</summary>
    public string? Database { get; }

    /// <summary>Whether its HELLO asked for read only and its WELCOME confirmed it, which the pool also keeps apart.</summary>
    public bool IsReadOnly { get; }

    /// <summary>Whether the server closed it or it was cut, which the loop of the protocol library sees as soon as it happens.</summary>
    public bool IsClosed => Protocol.Closed.IsCompleted;

    /// <summary>Ends when the server closes it, it is cut or it is disposed.</summary>
    public Task Closed => Protocol.Closed;

    /// <summary>The version of the server its WELCOME gave, which the ADO.NET provider shows as ServerVersion.</summary>
    public string ServerVersion => Protocol.Welcome.Server;

    /// <summary>Whether its WELCOME said that the session is of the admin of the server, whatever its name.</summary>
    public bool IsAdmin => Protocol.Welcome.Admin;

    /// <summary>The sessionState of its last DONE: null while a request runs or after one without DONE, which counts as state.</summary>
    public bool? SessionState => Protocol.SessionState;

    public static async Task<ClientConnection> OpenAsync(ClientSettings settings, string? database, bool readOnly)
    {
        ServerCertificateTrust trust = new ServerCertificateTrust(settings.CertificateFingerprint);
        using CancellationTokenSource timeout = new CancellationTokenSource(settings.Timeout);
        SessionConnection protocol;
        try
        {
            protocol = await SessionConnection.ConnectAsync(settings.Host, settings.Port, OptionsOf(settings, database, trust, readOnly), timeout.Token);
        }
        catch(Exception failed) when (ConnectionErrors.IsOfConnecting(failed))
        {
            throw ConnectionErrors.OfConnecting(failed, settings, trust, timeout.IsCancellationRequested);
        }
        return new ClientConnection(protocol, database, settings.ReadOnly || readOnly);
    }

    public static ConnectionOptions OptionsOf(ClientSettings settings, string? database, ServerCertificateTrust trust, bool readOnly = false) => new ConnectionOptions
    {
        Database = database,
        User = settings.Username,
        Password = settings.Password,
        ClientName = settings.ApplicationName,
        TargetHost = settings.Host,
        AdminEntry = settings.AdminEntry,
        ReadOnly = settings.ReadOnly || readOnly,
        RemoteCertificateValidation = trust.Validate
    };

    [RequiresUnreferencedCode("The properties of anonymous parameters are read by reflection.")]
    [RequiresDynamicCode("An object of a class or a dictionary inside a parameter is read with System.Text.Json.")]
    public async Task<IReadOnlyList<SqlStatementResult>> ExecuteAsync(string sql, object? parameters, CancellationToken cancellationToken = default,
        string? expects = null, string? caller = null)
    {
        Request request = await StartAsync(sql, parameters, expects, caller);
        ScriptResult script;
        await using(CancelOn(request, cancellationToken))
            script = await DomainErrorsOfAsync(request.ReadScriptAsync);
        IReadOnlyList<SqlStatementResult>? results = RemoteResults.Of(script);
        if(results is null)
            throw await ViolationAsync(RemoteErrors.UnknownSeverity());
        return results;
    }

    [RequiresUnreferencedCode("The properties of anonymous parameters are read by reflection.")]
    [RequiresDynamicCode("An object of a class or a dictionary inside a parameter is read with System.Text.Json.")]
    public Task<Request> StartAsync(string sql, object? parameters, string? expects, string? caller) =>
        DomainErrorsOfAsync(() => Protocol.StartExecuteAsync(sql, parameters, expects, caller));

    /// <summary>CANCEL for the request when the token is cancelled, also at once when it already is: after its EXECUTE, which has gone.</summary>
    public CancellationTokenRegistration CancelOn(Request request, CancellationToken cancellationToken) =>
        cancellationToken.Register(() => Protocol.CancelQuietly(request.RequestId));

    /// <summary>CANCEL for the request now, ignoring a connection already closed.</summary>
    public void CancelQuietly(Request request) => Protocol.CancelQuietly(request.RequestId);

    /// <summary>The next message of a request, a FAILURE or a cut as the exception of the domain.</summary>
    public async Task<Message> ReadAsync(Request request)
    {
        Message message = await DomainErrorsOfAsync(() => request.ReadAsync().AsTask());
        if(message.Type == MessageType.Failure)
        {
            Failure failure = BodyJson.Read<Failure>(message.Body);
            throw ConnectionErrors.OfFailure(failure.SqlState, failure.Message);
        }
        return message;
    }

    public Task SendAsync(Func<Task> send) => DomainErrorsOfAsync(async () =>
    {
        await send();
        return true;
    });

    [RequiresUnreferencedCode("A dictionary as a key is converted to JSON with System.Text.Json.")]
    [RequiresDynamicCode("A dictionary as a key is converted to JSON with System.Text.Json.")]
    public Task<bool> CopyBlobToAsync(string table, object key, string column, Stream destination, CancellationToken cancellationToken) =>
        BlobErrorsOfAsync(() => Protocol.ReadBlobAsync(table, key, column, destination, cancellationToken));

    [RequiresUnreferencedCode("A dictionary as a key is converted to JSON with System.Text.Json.")]
    [RequiresDynamicCode("A dictionary as a key is converted to JSON with System.Text.Json.")]
    public Task WriteBlobAsync(string table, object key, string column, Stream content, CancellationToken cancellationToken) =>
        BlobErrorsOfAsync(async () =>
        {
            await Protocol.WriteBlobAsync(table, key, column, content, cancellationToken);
            return true;
        });

    /// <summary>The exception of what closed it, with <paramref name="reason"/> after the message: the FAILURE of the server, or a cut (08006).</summary>
    public async Task<AmbesaSqlException> ClosingErrorAsync(string reason)
    {
        Failure? failure = await Protocol.Closed;
        return failure is null ? ConnectionErrors.OfFailure(FailureException.CONNECTION_FAILURE, ("The connection with the server was cut. " + reason).TrimEnd())
            : ConnectionErrors.OfFailure(failure.SqlState, (failure.Message + " " + reason).TrimEnd());
    }

    /// <summary>RESET: the session is left as just opened; a user that can no longer enter is 28000 and closes it.</summary>
    public Task ResetAsync() => DomainErrorsOfAsync(() => Protocol.ResetAsync());

    public Task PingAsync(CancellationToken cancellationToken) => DomainErrorsOfAsync(async () =>
    {
        await Protocol.PingAsync(cancellationToken);
        return true;
    });

    /// <summary>The next NOTIFICATION of the connection as the Notification of the engine; a cancelled token is OperationCanceledException, as locally.</summary>
    public async Task<Notification> ReadNotificationAsync(CancellationToken cancellationToken)
    {
        NotificationMessage message = await DomainErrorsOfAsync(() => Protocol.ReadNotificationAsync(cancellationToken).AsTask());
        return new Notification(message.Database, message.Channel, message.Payload, message.ProcessId) { Event = message.Event };
    }

    /// <summary>A fault of the protocol found by the client: the connection is closed, as the specification asks.</summary>
    public async Task<ServerConnectionException> ViolationAsync(ServerConnectionException violation)
    {
        await DisposeAsync();
        return violation;
    }

    public ValueTask DisposeAsync() => Protocol.DisposeAsync();

    private async Task<T> BlobErrorsOfAsync<T>(Func<Task<T>> transfer)
    {
        T result;
        try
        {
            result = await DomainErrorsOfAsync(transfer);
        }
        catch(StatementErrorException failed)
        {
            SqlStatementError? error = RemoteErrors.Of(failed.Error);
            throw error is null ? await ViolationAsync(RemoteErrors.UnknownSeverity()) : error.ToException();
        }
        return result;
    }

    private static async Task<T> DomainErrorsOfAsync<T>(Func<Task<T>> call)
    {
        T result;
        try
        {
            result = await call();
        }
        catch(FailureException failure)
        {
            throw ConnectionErrors.OfFailure(failure.SqlState, failure.Message);
        }
        catch(Exception cut) when (cut is IOException or ObjectDisposedException or InvalidOperationException)
        {
            throw ConnectionErrors.OfCut(cut);
        }
        return result;
    }
}

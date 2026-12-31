using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using AmbesaSql.Client.Connections;

namespace AmbesaSql.Client.Sessions;

/// <summary>
/// A session on the server: one connection of the pool, which is one session of its engine, so USE, SET and BEGIN last
/// from one call to the next. The one of a scope connects on its first call; the one of OpenAsync, when it opens. One call at a time,
/// one after the other, as the engine does in its session; a call while a QueryJsonStreamAsync is open first reads the rest of it into memory.
/// Disposing it gives its connection back to the pool, or closes it in the middle of a call.
/// </summary>
[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "The client is not compatible with Native AOT, as the engine.")]
[UnconditionalSuppressMessage("AOT", "IL3050", Justification = "The client is not compatible with Native AOT, as the engine.")]
internal sealed class RemoteDatabaseSession : IRemoteScriptSession, ISessionDisconnection
{
    private readonly SessionConnectionHolder Holder;
    private readonly Action<RemoteDatabaseSession> Released;
    private readonly SemaphoreSlim OneCallAtATime = new SemaphoreSlim(1, 1);
    private readonly CancellationTokenSource Disposing = new CancellationTokenSource();
    private readonly TimeSpan Keepalive;
    private readonly bool SingleStatement;

    private IOpenStream? OpenStream;
    private volatile bool Disposed;

    public RemoteDatabaseSession(SessionConnectionHolder holder, TimeSpan keepalive, bool singleStatement, Action<RemoteDatabaseSession> released)
    {
        Holder = holder;
        Keepalive = keepalive;
        SingleStatement = singleStatement;
        Released = released;
        Holder.WatchClosing(error => Disconnected?.Invoke(this, new SessionDisconnectedEventArgs(error)));
    }

    public event EventHandler<SessionDisconnectedEventArgs>? Disconnected;

    public bool IsDisconnected => Holder.IsDisconnected;

    /// <summary>The version of the server its WELCOME gave, for the ServerVersion of the ADO.NET provider.</summary>
    public string ServerVersion => Holder.ServerVersion;

    public bool IsAdmin => Holder.IsAdmin;

    public Task<IReadOnlyList<SqlStatementResult>> ExecuteAsync(string sql) => ExecuteAsync(sql, null);

    public Task<IReadOnlyList<SqlStatementResult>> ExecuteAsync(string sql, object? parameters, CancellationToken cancellationToken = default) =>
        InTurnAsync(connection => connection.ExecuteAsync(sql, parameters, cancellationToken, ExpectedOfAScript(null)));

    public async Task<SqlRowsJson> QueryJsonAsync(string sql, object? parameters = null, CancellationToken cancellationToken = default)
    {
        SqlStatementResult result = await OneStatementAsync(sql, parameters, Expects.ROWS, nameof(QueryJsonAsync), cancellationToken);
        return new SqlRowsJson(result.RowsJson!, result.OutputNames);
    }

    public IAsyncEnumerable<SqlRowsJson> QueryJsonStreamAsync(string sql, object? parameters = null, CancellationToken cancellationToken = default) =>
        RemoteQueryStream.BlocksAsync(this, sql, parameters, cancellationToken);

    public async Task<int> ExecuteNonQueryAsync(string sql, object? parameters = null, CancellationToken cancellationToken = default) =>
        (await OneStatementAsync(sql, parameters, Expects.ONE_STATEMENT, nameof(ExecuteNonQueryAsync), cancellationToken)).AffectedRows;

    public Task<IReadOnlyList<SqlStatementResult>> ExecuteAsync(string sql, CancellationToken cancellationToken) => ExecuteAsync(sql, null, cancellationToken);

    public Task<SqlRowsJson> QueryJsonAsync(string sql, CancellationToken cancellationToken) => QueryJsonAsync(sql, null, cancellationToken);

    public IAsyncEnumerable<SqlRowsJson> QueryJsonStreamAsync(string sql, CancellationToken cancellationToken) => QueryJsonStreamAsync(sql, null, cancellationToken);

    public Task<int> ExecuteNonQueryAsync(string sql, CancellationToken cancellationToken) => ExecuteNonQueryAsync(sql, null, cancellationToken);

    public IAsyncEnumerable<Notification> ReadNotificationsAsync(CancellationToken cancellationToken = default) =>
        RemoteNotifications.ReadAsync(() => InTurnAsync(connection => Task.FromResult(connection)), Keepalive, Disposing.Token, cancellationToken);

    public Task<bool> CopyBlobToAsync(string tableName, object primaryKey, string columnName, Stream destination, CancellationToken cancellationToken = default) =>
        InTurnAsync(connection => connection.CopyBlobToAsync(tableName, primaryKey, columnName, destination, cancellationToken));

    public Task WriteBlobAsync(string tableName, object primaryKey, string columnName, Stream content, CancellationToken cancellationToken = default) =>
        InTurnAsync(async connection =>
        {
            await connection.WriteBlobAsync(tableName, primaryKey, columnName, content, cancellationToken);
            return true;
        });

    /// <summary>The EXECUTE of a QueryJsonStreamAsync, which becomes the open stream of the session.</summary>
    public Task<RemoteRowStream> StartStreamAsync(string sql, object? parameters, CancellationToken cancellationToken) => InTurnAsync(async connection =>
    {
        Request request = await connection.StartAsync(sql, parameters, Expects.ROWS, nameof(QueryJsonStreamAsync));
        RemoteRowStream stream = new RemoteRowStream(connection, request, connection.CancelOn(request, cancellationToken));
        OpenStream = stream;
        return stream;
    });

    public Task<string?> NextBlockAsync(RemoteRowStream stream) => InTurnAsync(_ => stream.NextBlockAsync(), stream);

    /// <summary>The EXECUTE of a script read by parts for the ADO.NET provider, which becomes the open stream of the session.</summary>
    public async Task<IRemoteScript> StartScriptAsync(string sql, object? parameters, CancellationToken cancellationToken, bool? singleStatement = null) =>
        new RemoteScript(this, await InTurnAsync(async connection =>
        {
            Request request = await connection.StartAsync(sql, parameters, ExpectedOfAScript(singleStatement), null);
            RemoteScriptStream stream = new RemoteScriptStream(connection, request, connection.CancelOn(request, cancellationToken));
            OpenStream = stream;
            return stream;
        }));

    public Task<ScriptPart?> NextPartAsync(RemoteScriptStream stream) => InTurnAsync(_ => stream.NextPartAsync(), stream);

    /// <summary>The end of a script read by parts, also left before its last part: the rest is read and dropped.</summary>
    public Task EndScriptAsync(RemoteScriptStream stream) => Disposed ? Task.CompletedTask : InTurnAsync(async _ =>
    {
        if(OpenStream == stream)
            OpenStream = null;
        await stream.DrainAsync();
        return true;
    }, stream);

    /// <summary>The end of a QueryJsonStreamAsync, also left before its last row (CLOSE); after the session is disposed there is nothing to close.</summary>
    public Task EndStreamAsync(RemoteRowStream stream) => Disposed ? Task.CompletedTask : InTurnAsync(async _ =>
    {
        if(OpenStream == stream)
            OpenStream = null;
        await stream.CloseAsync();
        return true;
    }, stream);

    /// <summary>
    /// Between two calls, an open QueryJsonStreamAsync is closed with CLOSE and the connection goes back to the pool;
    /// in the middle of a call, or when CLOSE fails, the connection is closed, which rolls back its open transaction.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if(!Disposed)
        {
            Disposed = true;
            Disposing.Cancel();
            bool betweenCalls = OneCallAtATime.Wait(0);
            try
            {
                if(betweenCalls && await ClosedOpenStreamAsync())
                    await Holder.ReleaseAsync();
                else
                    await Holder.DiscardAsync();
            }
            finally
            {
                if(betweenCalls)
                    OneCallAtATime.Release();
            }
            Released(this);
        }
    }

    private async Task<bool> ClosedOpenStreamAsync()
    {
        IOpenStream? open = OpenStream;
        OpenStream = null;
        bool closed = true;
        try
        {
            if(open is not null)
                closed = await open.EndBeforeReturningAsync();
        }
        catch(AmbesaSqlException)
        {
            closed = false;
        }
        return closed;
    }

    /// <summary>The "expects" of a text that may be a script: one statement when the call, or without it the session, admits no more. Without a caller, the server answers with its fixed message.</summary>
    private string? ExpectedOfAScript(bool? singleStatement) => singleStatement ?? SingleStatement ? Expects.ONE_STATEMENT : null;

    private async Task<SqlStatementResult> OneStatementAsync(string sql, object? parameters, string expects, string caller, CancellationToken cancellationToken)
    {
        SqlStatementResult result = (await InTurnAsync(connection => connection.ExecuteAsync(sql, parameters, cancellationToken, expects, caller))).Single();
        if(result.Error is SqlStatementError error)
            throw error.ToException();
        return result;
    }

    /// <summary>
    /// The connection of the session for a call. A disposed session gives none, 08003 as a disposed client, and one disposed while its call
    /// took a connection closes it: nobody else would, and it would keep its database in use.
    /// </summary>
    private async Task<ClientConnection> ConnectionAsync()
    {
        ClientConnection? connection = Disposed ? null : await Holder.ReadyAsync();
        if(connection is null || Disposed)
        {
            await Holder.DiscardAsync();
            throw new ServerConnectionException("08003", "The session was disposed: it takes no more calls.");
        }
        return connection;
    }

    /// <summary>A call on the connection of the session, once the one before ended; an open stream other than <paramref name="asking"/> is read first.</summary>
    private async Task<T> InTurnAsync<T>(Func<ClientConnection, Task<T>> call, IOpenStream? asking = null)
    {
        T result;
        await OneCallAtATime.WaitAsync();
        try
        {
            ClientConnection connection = await ConnectionAsync();
            IOpenStream? open = OpenStream;
            if(open is not null && open != asking)
            {
                OpenStream = null;
                await open.ReadTheRestAsync();
            }
            result = await call(connection);
        }
        finally
        {
            OneCallAtATime.Release();
        }
        return result;
    }
}

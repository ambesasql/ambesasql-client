using System.Collections.Concurrent;
using AmbesaSql.Client.Connections;
using AmbesaSql.Client.ConnectionStrings;
using AmbesaSql.Client.Pooling;
using AmbesaSql.Client.Sessions;

namespace AmbesaSql.Client;

/// <summary>
/// The pool of connections of a connection string to AmbesaSQL Server, with the same interfaces as the
/// engine: each session of <see cref="OpenAsync(string?, bool, bool?)"/> holds a connection of the pool, and does locally what the engine does. The
/// connection string is read when it is made: a wrong one is <see cref="InvalidConnectionStringException"/>. Disposing it disposes its
/// sessions and closes its connections.
/// </summary>
public sealed class AmbesaSqlClient : IAmbesaSqlDatabases, IAsyncDisposable
{
    private readonly ClientSettings Settings;
    private readonly IConnectionSource Connections;
    private readonly ConcurrentDictionary<RemoteDatabaseSession, bool> OpenSessions = new ConcurrentDictionary<RemoteDatabaseSession, bool>();

    public AmbesaSqlClient(string connectionString)
        : this(ClientSettings.Parse(connectionString))
    {
    }

    public AmbesaSqlClient(ClientSettings settings)
    {
        Settings = settings;
        Connections = settings.Pool.Pooling ? new ConnectionPool(settings) : new UnpooledConnections(settings);
    }

    /// <summary>
    /// A session whose current database is <paramref name="databaseName"/>, or the one of the connection string without it, with its connection at
    /// once; the errors of the connection, of the user and of the database come from here, as locally. With <paramref name="readOnly"/>, or Read Only in the
    /// connection string, its connection is read only: the server opens its session locked, and nothing unlocks it. With <paramref name="singleStatement"/>
    /// its ExecuteAsync admits one statement in each call, and with false it runs scripts, whatever Single Statement of the connection string says.
    /// </summary>
    public async Task<IDatabaseSession> OpenAsync(string? databaseName = null, bool readOnly = false, bool? singleStatement = null)
    {
        string? database = databaseName ?? Settings.Database;
        bool readOnlyConnection = readOnly || Settings.ReadOnly;
        ClientConnection connection = await Connections.TakeAsync(database, readOnlyConnection);
        return SessionOn(new SessionConnectionHolder(Connections, database, readOnlyConnection, connection), singleStatement);
    }

    /// <summary>A session on <paramref name="databaseName"/> that has given its password, as USE name PASSWORD does, also read only.</summary>
    public async Task<IDatabaseSession> OpenAsync(string databaseName, string password, bool readOnly = false, bool? singleStatement = null)
    {
        bool readOnlyConnection = readOnly || Settings.ReadOnly;
        ClientConnection connection = await Connections.TakeAsync(databaseName, readOnlyConnection);
        SqlStatementResult used;
        try
        {
            used = (await connection.ExecuteAsync($"USE {databaseName} PASSWORD @password", new Dictionary<string, object?> { ["password"] = password })).Single();
        }
        catch(AmbesaSqlException)
        {
            await Connections.DiscardAsync(connection);
            throw;
        }
        if(used.Error is SqlStatementError error)
        {
            await Connections.ReturnAsync(connection);
            throw error.ToException();
        }
        return SessionOn(new SessionConnectionHolder(Connections, databaseName, readOnlyConnection, connection), singleStatement);
    }

    /// <summary>The session of a scope: it takes its connection on its first call, with the database of the connection string.</summary>
    internal RemoteDatabaseSession OpenOnFirstCall() => SessionOn(new SessionConnectionHolder(Connections, Settings.Database, Settings.ReadOnly), null);

    public async ValueTask DisposeAsync()
    {
        foreach(RemoteDatabaseSession session in OpenSessions.Keys.ToList())
            await session.DisposeAsync();
        await Connections.DisposeAsync();
    }

    private RemoteDatabaseSession SessionOn(SessionConnectionHolder holder, bool? singleStatement)
    {
        RemoteDatabaseSession session = new RemoteDatabaseSession(holder, Settings.Pool.Keepalive, singleStatement ?? Settings.SingleStatement, Release);
        OpenSessions.TryAdd(session, true);
        return session;
    }

    private void Release(RemoteDatabaseSession session) => OpenSessions.TryRemove(session, out _);
}

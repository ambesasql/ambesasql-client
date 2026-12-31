using AmbesaSql.Client.Connections;
using AmbesaSql.Client.Pooling;

namespace AmbesaSql.Client.Sessions;

/// <summary>
/// The connection of a session: the one of OpenAsync, taken when it opens, or the one of a scope, taken on its
/// first call, both from the source of its AmbesaSqlClient and with the database of its HELLO and its read-only mode; disposing the
/// session gives it back.
/// </summary>
internal sealed class SessionConnectionHolder(IConnectionSource source, string? database, bool readOnly, ClientConnection? connection = null)
{
    private const string HAD_STATE = "The session had state (a transaction, USE, a password, LISTEN or a temporary table), which another connection would not have; "
        + "dispose it and open another.";
    private ClientConnection? Connection = connection;
    private ClientConnection? Lost;
    private WatchedConnection? Watched;
    private Action<AmbesaSqlException>? ClosedWhileHeld;

    /// <summary>The version of the server of its connection, or empty before the session of a scope takes one.</summary>
    public string ServerVersion => (Connection ?? Lost)?.ServerVersion ?? string.Empty;

    /// <summary>Whether its connection is of the admin of the server; false before the session of a scope takes one.</summary>
    public bool IsAdmin => (Connection ?? Lost)?.IsAdmin ?? false;

    /// <summary>Whether the connection it holds is closed, or a closed one left the session broken.</summary>
    public bool IsDisconnected => Lost is not null || Connection is { IsClosed: true };

    /// <summary>
    /// From now on, <paramref name="closedWhileHeld"/> is called with the error that closed each connection it holds when the server closes it or
    /// it is cut, but not when the session gives it back or closes it.
    /// </summary>
    public void WatchClosing(Action<AmbesaSqlException> closedWhileHeld)
    {
        ClosedWhileHeld = closedWhileHeld;
        if(Connection is not null)
            Watch(Connection);
    }

    /// <summary>
    /// The connection for the next call of the session, taken now if it has none yet. One the server closed, or that was cut, while the session
    /// did nothing is replaced by another when the last DONE said the session had no state; with state, or not knowing it, the call gives
    /// the error that closed it, and so does every call after it: the session is broken.
    /// </summary>
    public async Task<ClientConnection> ReadyAsync()
    {
        if(Lost is not null)
            throw await Lost.ClosingErrorAsync(HAD_STATE);
        if(Connection is { IsClosed: true } closed)
        {
            Connection = null;
            await source.DiscardAsync(closed);
            if(closed.SessionState != false)
            {
                Lost = closed;
                throw await closed.ClosingErrorAsync(HAD_STATE);
            }
        }
        if(Connection is null)
        {
            Connection = await source.TakeAsync(database, readOnly);
            Watch(Connection);
        }
        return Connection;
    }

    /// <summary>Gives the connection back to the source, when the session is disposed between two calls.</summary>
    public async Task ReleaseAsync()
    {
        ClientConnection? held = GiveUp();
        if(held is not null)
            await source.ReturnAsync(held);
    }

    /// <summary>Closes the connection, which serves nobody else: the session is disposed in the middle of a call, or of a QueryJsonStreamAsync that could not end.</summary>
    public async Task DiscardAsync()
    {
        ClientConnection? held = GiveUp();
        if(held is not null)
            await source.DiscardAsync(held);
    }

    private ClientConnection? GiveUp()
    {
        ClientConnection? held = Interlocked.Exchange(ref Connection, null);
        if(Watched is not null)
            Watched.GivenUp = true;
        return held;
    }

    private void Watch(ClientConnection held)
    {
        if(ClosedWhileHeld is Action<AmbesaSqlException> closedWhileHeld)
        {
            WatchedConnection watched = new WatchedConnection();
            Watched = watched;
            _ = WarnWhenClosedAsync(held, watched, closedWhileHeld);
        }
    }

    private static async Task WarnWhenClosedAsync(ClientConnection held, WatchedConnection watched, Action<AmbesaSqlException> closedWhileHeld)
    {
        await held.Closed;
        if(!watched.GivenUp)
            closedWhileHeld(await held.ClosingErrorAsync(string.Empty));
    }

    /// <summary>Whether the session gave its connection up, after which its closing is no disconnection.</summary>
    private sealed class WatchedConnection
    {
        private volatile bool GivenUpByTheSession;

        public bool GivenUp
        {
            get => GivenUpByTheSession;
            set => GivenUpByTheSession = value;
        }
    }
}

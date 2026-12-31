using AmbesaSql.Client.Connections;
using AmbesaSql.Client.ConnectionStrings;

namespace AmbesaSql.Client.Pooling;

/// <summary>
/// The pool of an AmbesaSqlClient: at most Maximum Pool Size connections, in use, free or opening, of any
/// database. A session takes the free one of its database and its read-only mode used last; without one it opens another, closing a
/// free one of another database when the pool is full; with none, it waits in order of arrival up to the Timeout of the connection string, and then it is 53300. A
/// returned connection goes first to whoever waits. The free ones that the server closed or that pass Connection Idle Lifetime are closed,
/// when one is taken and every 10 s.
/// </summary>
internal sealed class ConnectionPool : IConnectionSource
{
    private static readonly TimeSpan PruningInterval = TimeSpan.FromSeconds(10);
    private readonly object Gate = new object();
    private readonly ClientSettings Settings;
    private readonly IdleConnections Idle = new IdleConnections();
    private readonly LinkedList<PoolWaiter> Waiters = new LinkedList<PoolWaiter>();
    private readonly Timer Pruning;
    private int Count;
    private bool Disposed;

    public ConnectionPool(ClientSettings settings)
    {
        Settings = settings;
        Pruning = new Timer(_ => _ = CloseAsync(TakeExpired()), null, PruningInterval, PruningInterval);
    }

    /// <summary>The 08003 of a session of a disposed client, with pool or without it.</summary>
    public static ServerConnectionException Closed() =>
        new ServerConnectionException("08003", "The AmbesaSqlClient was disposed: its sessions take no more connections.");

    public async Task<ClientConnection> TakeAsync(string? database, bool readOnly)
    {
        ClientConnection? found;
        ClientConnection? evicted = null;
        PoolWaiter? waiter = null;
        bool opens = false;
        List<ClientConnection> expired = TakeExpired();
        lock(Gate)
        {
            if(Disposed)
                throw Closed();
            found = Idle.TakeMostRecentOf(database, readOnly);
            if(found is null && Count < Settings.Pool.MaximumPoolSize)
            {
                Count++;
                opens = true;
            }
            else if(found is null)
            {
                evicted = Idle.TakeOldest();
                opens = evicted is not null;
                waiter = opens ? null : Waiters.AddLast(new PoolWaiter(database, readOnly)).Value;
            }
        }
        await CloseAsync(expired);
        if(evicted is not null)
            await evicted.DisposeAsync();
        return found ?? (opens ? await OpenInItsPlaceAsync(database, readOnly) : await WaitAsync(waiter!));
    }

    /// <summary>A connection with state, or whose state is unknown, is cleaned with RESET first; one that cannot be cleaned is closed.</summary>
    public async Task ReturnAsync(ClientConnection connection)
    {
        if(connection.IsClosed || (connection.SessionState != false && !await CleanedAsync(connection)))
            await DiscardAsync(connection);
        else
        {
            PoolWaiter? waiter = null;
            bool closes = false;
            lock(Gate)
            {
                closes = Disposed;
                Count -= Disposed ? 1 : 0;
                waiter = Disposed ? null : FirstWaiter();
                if(!Disposed && waiter is null)
                    Idle.Add(connection);
            }
            if(waiter is not null && waiter.Wants(connection))
                waiter.Given.TrySetResult(connection);
            else if(waiter is not null || closes)
            {
                await connection.DisposeAsync();
                waiter?.Given.TrySetResult(null);
            }
        }
    }

    public async Task DiscardAsync(ClientConnection connection)
    {
        await connection.DisposeAsync();
        GiveThePlaceAway();
    }

    public async ValueTask DisposeAsync()
    {
        List<ClientConnection> free;
        List<PoolWaiter> waiting;
        lock(Gate)
        {
            Disposed = true;
            free = Idle.TakeAll();
            Count -= free.Count;
            waiting = Waiters.ToList();
            Waiters.Clear();
        }
        await Pruning.DisposeAsync();
        foreach(PoolWaiter waiter in waiting)
            waiter.Given.TrySetException(new ServerConnectionException("08003", "The AmbesaSqlClient was disposed while a session waited for room in its pool."));
        await CloseAsync(free);
    }

    /// <summary>Opens a connection in a place already counted; if it cannot, the place goes to whoever waits.</summary>
    private async Task<ClientConnection> OpenInItsPlaceAsync(string? database, bool readOnly)
    {
        ClientConnection opened;
        try
        {
            opened = await ClientConnection.OpenAsync(Settings, database, readOnly);
        }
        catch(AmbesaSqlException)
        {
            GiveThePlaceAway();
            throw;
        }
        return opened;
    }

    private async Task<ClientConnection> WaitAsync(PoolWaiter waiter)
    {
        Task<ClientConnection?> given = waiter.Given.Task;
        bool timedOut = false;
        if(await Task.WhenAny(given, Task.Delay(Settings.Timeout)) != given)
        {
            lock(Gate)
                timedOut = Waiters.Remove(waiter);
        }
        if(timedOut)
            throw new TooManyConnectionsException($"The connection pool of the client has its Maximum Pool Size ({Settings.Pool.MaximumPoolSize}) connections in use, "
                + $"and none was returned within its Timeout ({Settings.Timeout.TotalSeconds:0} s). Dispose the sessions that are no longer used, or raise Maximum Pool Size.");
        return await given ?? await OpenInItsPlaceAsync(waiter.Database, waiter.ReadOnly);
    }

    /// <summary>The place of a connection that closed: to the first that waits, to open its own, or free.</summary>
    private void GiveThePlaceAway()
    {
        PoolWaiter? waiter;
        lock(Gate)
        {
            waiter = FirstWaiter();
            Count -= waiter is null ? 1 : 0;
        }
        waiter?.Given.TrySetResult(null);
    }

    private PoolWaiter? FirstWaiter()
    {
        PoolWaiter? first = Waiters.First?.Value;
        if(first is not null)
            Waiters.RemoveFirst();
        return first;
    }

    private List<ClientConnection> TakeExpired()
    {
        List<ClientConnection> expired;
        lock(Gate)
        {
            expired = Idle.TakeExpired(Settings.Pool.ConnectionIdleLifetime);
            Count -= expired.Count;
        }
        return expired;
    }

    /// <summary>RESET: the server opens a new session of the same user on the database of HELLO.</summary>
    private static async Task<bool> CleanedAsync(ClientConnection connection)
    {
        bool cleaned;
        try
        {
            await connection.ResetAsync();
            cleaned = !connection.IsClosed && connection.SessionState == false;
        }
        catch(AmbesaSqlException)
        {
            cleaned = false;
        }
        return cleaned;
    }

    private static async Task CloseAsync(List<ClientConnection> connections)
    {
        foreach(ClientConnection connection in connections)
            await connection.DisposeAsync();
    }
}

using AmbesaSql.Client.Connections;

namespace AmbesaSql.Client.Pooling;

/// <summary>
/// The free connections of a pool, each with the moment it came back; its owner holds the lock. The one used most recently is given first,
/// so that the others reach their Connection Idle Lifetime and close.
/// </summary>
internal sealed class IdleConnections
{
    private readonly List<IdleConnection> Free = new List<IdleConnection>();

    public void Add(ClientConnection connection) => Free.Add(new IdleConnection(connection, Environment.TickCount64));

    /// <summary>The one of that database and that read-only mode returned last, or null.</summary>
    public ClientConnection? TakeMostRecentOf(string? database, bool readOnly)
    {
        int index = Free.FindLastIndex(idle => idle.Connection.IsReadOnly == readOnly && string.Equals(idle.Connection.Database, database, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? null : TakeAt(index);
    }

    /// <summary>The one returned first, of any database, or null: it makes room for another database when the pool is full.</summary>
    public ClientConnection? TakeOldest() => Free.Count == 0 ? null : TakeAt(0);

    /// <summary>Those the server closed and those free for longer than <paramref name="lifetime"/>, taken out to be closed.</summary>
    public List<ClientConnection> TakeExpired(TimeSpan lifetime)
    {
        long now = Environment.TickCount64;
        List<IdleConnection> expired = Free.Where(idle => idle.Connection.IsClosed || now - idle.ReturnedAt >= (long)lifetime.TotalMilliseconds).ToList();
        Free.RemoveAll(expired.Contains);
        return expired.Select(idle => idle.Connection).ToList();
    }

    public List<ClientConnection> TakeAll()
    {
        List<ClientConnection> all = Free.Select(idle => idle.Connection).ToList();
        Free.Clear();
        return all;
    }

    private ClientConnection TakeAt(int index)
    {
        ClientConnection connection = Free[index].Connection;
        Free.RemoveAt(index);
        return connection;
    }

    private sealed record IdleConnection(ClientConnection Connection, long ReturnedAt);
}

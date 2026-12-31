namespace AmbesaSql.Client.ConnectionStrings;

/// <summary>
/// The pool and the PING of a session that listens: Pooling on, at most
/// 100 connections as Npgsql, a free one closed after 180 s and a PING every 60 s, both below the load balancers of Azure and AWS. Without
/// pooling, Maximum Pool Size and Connection Idle Lifetime are an error, since there is no pool to apply them to.
/// </summary>
public sealed record PoolSettings(bool Pooling, int MaximumPoolSize, TimeSpan ConnectionIdleLifetime, TimeSpan Keepalive)
{
    private const int DEFAULT_MAXIMUM_POOL_SIZE = 100;
    private const int MOST_CONNECTIONS = 10000;
    private const int DEFAULT_IDLE_LIFETIME_SECONDS = 180;
    private const int MOST_IDLE_LIFETIME_SECONDS = 86400;
    private const int DEFAULT_KEEPALIVE_SECONDS = 60;
    private const int MOST_KEEPALIVE_SECONDS = 3600;

    public static readonly PoolSettings Default = new PoolSettings(true, DEFAULT_MAXIMUM_POOL_SIZE,
        TimeSpan.FromSeconds(DEFAULT_IDLE_LIFETIME_SECONDS), TimeSpan.FromSeconds(DEFAULT_KEEPALIVE_SECONDS));

    internal static PoolSettings Read(IReadOnlyDictionary<string, string> values)
    {
        bool pooling = !values.TryGetValue(ConnectionStringKeys.POOLING, out string? written) || PoolingOf(written);
        if(!pooling)
            RefuseWithoutPool(values, ConnectionStringKeys.MAXIMUM_POOL_SIZE, ConnectionStringKeys.CONNECTION_IDLE_LIFETIME);
        return new PoolSettings(pooling,
            values.TryGetValue(ConnectionStringKeys.MAXIMUM_POOL_SIZE, out string? size)
                ? ConnectionStringNumbers.Of(ConnectionStringKeys.MAXIMUM_POOL_SIZE, size, 1, MOST_CONNECTIONS) : DEFAULT_MAXIMUM_POOL_SIZE,
            TimeSpan.FromSeconds(values.TryGetValue(ConnectionStringKeys.CONNECTION_IDLE_LIFETIME, out string? lifetime)
                ? ConnectionStringNumbers.Of(ConnectionStringKeys.CONNECTION_IDLE_LIFETIME, lifetime, 1, MOST_IDLE_LIFETIME_SECONDS) : DEFAULT_IDLE_LIFETIME_SECONDS),
            TimeSpan.FromSeconds(values.TryGetValue(ConnectionStringKeys.KEEPALIVE, out string? keepalive)
                ? ConnectionStringNumbers.Of(ConnectionStringKeys.KEEPALIVE, keepalive, 1, MOST_KEEPALIVE_SECONDS) : DEFAULT_KEEPALIVE_SECONDS));
    }

    private static bool PoolingOf(string written) =>
        bool.TryParse(written.Trim(), out bool pooling) ? pooling
            : throw new InvalidConnectionStringException(ConnectionStringKeys.POOLING, $"{ConnectionStringKeys.POOLING} is true or false.");

    private static void RefuseWithoutPool(IReadOnlyDictionary<string, string> values, params string[] keysOfThePool)
    {
        string? present = keysOfThePool.FirstOrDefault(values.ContainsKey);
        if(present is not null)
            throw new InvalidConnectionStringException(present, $"{present} is a key of the pool, and the connection string has {ConnectionStringKeys.POOLING}=false: "
                + "remove one of them.");
    }
}

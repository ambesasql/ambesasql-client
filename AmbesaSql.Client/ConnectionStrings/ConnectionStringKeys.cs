namespace AmbesaSql.Client.ConnectionStrings;

/// <summary>
/// The keys of the connection string, with the names of Npgsql and, as Npgsql does, the aliases of SqlClient.
/// The keys of the pool and of the PING of a session that listens are read by <see cref="PoolSettings"/>.
/// </summary>
public static class ConnectionStringKeys
{
    public const string HOST = "Host";
    public const string PORT = "Port";
    public const string DATABASE = "Database";
    public const string USERNAME = "Username";
    public const string PASSWORD = "Password";
    public const string APPLICATION_NAME = "Application Name";
    public const string TIMEOUT = "Timeout";
    public const string CERTIFICATE_FINGERPRINT = "Certificate Fingerprint";
    public const string POOLING = "Pooling";
    public const string MAXIMUM_POOL_SIZE = "Maximum Pool Size";
    public const string CONNECTION_IDLE_LIFETIME = "Connection Idle Lifetime";
    public const string KEEPALIVE = "Keepalive";
    public const string ADMIN_ENTRY = "Admin Entry";
    public const string READ_ONLY = "Read Only";
    public const string SINGLE_STATEMENT = "Single Statement";

    private static readonly IReadOnlyDictionary<string, string> NamesByKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [HOST] = HOST,
        ["Server"] = HOST,
        [PORT] = PORT,
        [DATABASE] = DATABASE,
        ["Initial Catalog"] = DATABASE,
        [USERNAME] = USERNAME,
        ["User ID"] = USERNAME,
        [PASSWORD] = PASSWORD,
        [APPLICATION_NAME] = APPLICATION_NAME,
        [TIMEOUT] = TIMEOUT,
        [CERTIFICATE_FINGERPRINT] = CERTIFICATE_FINGERPRINT,
        [POOLING] = POOLING,
        [MAXIMUM_POOL_SIZE] = MAXIMUM_POOL_SIZE,
        [CONNECTION_IDLE_LIFETIME] = CONNECTION_IDLE_LIFETIME,
        [KEEPALIVE] = KEEPALIVE,
        [ADMIN_ENTRY] = ADMIN_ENTRY,
        [READ_ONLY] = READ_ONLY,
        [SINGLE_STATEMENT] = SINGLE_STATEMENT
    };

    public static string AllNames => string.Join(", ", NamesByKey.Values.Distinct());

    /// <summary>The name of a key as written, by itself or by its alias, or null when the client does not know it.</summary>
    public static string? NameOf(string key) => NamesByKey.TryGetValue(key.Trim(), out string? name) ? name : null;

    public static string AliasesOf(string name) =>
        string.Join(", ", NamesByKey.Where(entry => entry.Value == name && entry.Key != name).Select(entry => entry.Key));
}

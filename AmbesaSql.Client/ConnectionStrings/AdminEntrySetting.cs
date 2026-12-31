namespace AmbesaSql.Client.ConnectionStrings;

/// <summary>
/// The key Admin Entry: true signs in by the admin entry of the server, which has no database and only one
/// connection, so Database and the keys of the pool are an error with it, and its connection goes outside the pool. Read Only is an error with it
/// too: the admin entry is never read only.
/// </summary>
internal static class AdminEntrySetting
{
    private static readonly string[] KeysItRefuses =
        [ConnectionStringKeys.DATABASE, ConnectionStringKeys.POOLING, ConnectionStringKeys.MAXIMUM_POOL_SIZE, ConnectionStringKeys.CONNECTION_IDLE_LIFETIME];

    public static bool Read(IReadOnlyDictionary<string, string> values)
    {
        bool adminEntry = ConnectionStringBooleans.Of(values, ConnectionStringKeys.ADMIN_ENTRY);
        string? refused = adminEntry ? KeysItRefuses.FirstOrDefault(values.ContainsKey) : null;
        if(refused is not null)
            throw new InvalidConnectionStringException(refused, $"{refused} does not go with {ConnectionStringKeys.ADMIN_ENTRY}=true: the admin entry has no database, "
                + "and its only connection opens and closes with its session, outside the pool. Remove one of them.");
        if(adminEntry && values.ContainsKey(ConnectionStringKeys.READ_ONLY))
            throw new InvalidConnectionStringException(ConnectionStringKeys.READ_ONLY, $"{ConnectionStringKeys.READ_ONLY} does not go with {ConnectionStringKeys.ADMIN_ENTRY}=true: the admin entry "
                + "only sees and ends sessions, and its session is never read only. Remove one of them.");
        return adminEntry;
    }
}

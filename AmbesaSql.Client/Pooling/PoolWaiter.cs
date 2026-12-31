using AmbesaSql.Client.Connections;

namespace AmbesaSql.Client.Pooling;

/// <summary>
/// A session that waits for room in a full pool, in order of arrival: it is given a returned connection of its database and of its read-only
/// mode, or null when it is given the place of one, to open its own.
/// </summary>
internal sealed class PoolWaiter(string? database, bool readOnly)
{
    public string? Database { get; } = database;

    public bool ReadOnly { get; } = readOnly;

    public TaskCompletionSource<ClientConnection?> Given { get; } = new TaskCompletionSource<ClientConnection?>(TaskCreationOptions.RunContinuationsAsynchronously);

    public bool Wants(ClientConnection connection) => connection.IsReadOnly == ReadOnly && string.Equals(connection.Database, Database, StringComparison.OrdinalIgnoreCase);
}

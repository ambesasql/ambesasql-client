using AmbesaSql.Client.Connections;
using AmbesaSql.Client.ConnectionStrings;

namespace AmbesaSql.Client.Pooling;

/// <summary>
/// Pooling=false: each session opens its connection and closes it when it is disposed, without RESET. Once the client
/// is disposed it opens none, with the 08003 of the pool.
/// </summary>
internal sealed class UnpooledConnections(ClientSettings settings) : IConnectionSource
{
    private volatile bool Disposed;

    public Task<ClientConnection> TakeAsync(string? database, bool readOnly) =>
        Disposed ? Task.FromException<ClientConnection>(ConnectionPool.Closed()) : ClientConnection.OpenAsync(settings, database, readOnly);

    public Task ReturnAsync(ClientConnection connection) => connection.DisposeAsync().AsTask();

    public Task DiscardAsync(ClientConnection connection) => connection.DisposeAsync().AsTask();

    public ValueTask DisposeAsync()
    {
        Disposed = true;
        return ValueTask.CompletedTask;
    }
}

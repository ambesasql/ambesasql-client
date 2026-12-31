using AmbesaSql.Client.Connections;

namespace AmbesaSql.Client.Pooling;

/// <summary>Where the sessions of an AmbesaSqlClient take their connections and give them back: its pool, or a new one each time without pooling.</summary>
internal interface IConnectionSource : IAsyncDisposable
{
    /// <summary>
    /// A connection whose HELLO has <paramref name="database"/>, read only when <paramref name="readOnly"/>, with the errors of connecting,
    /// or 53300 when the pool stays full.
    /// </summary>
    Task<ClientConnection> TakeAsync(string? database, bool readOnly);

    /// <summary>A connection a session no longer uses, which may serve another one.</summary>
    Task ReturnAsync(ClientConnection connection);

    /// <summary>A connection that must not serve anyone else, closed at once, which frees its place.</summary>
    Task DiscardAsync(ClientConnection connection);
}

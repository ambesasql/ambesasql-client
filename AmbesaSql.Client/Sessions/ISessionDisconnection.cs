namespace AmbesaSql.Client.Sessions;

/// <summary>
/// When the server closes the connection of a session, or it is cut, while the session holds it: as soon as it happens,
/// also between two calls. Every session that <see cref="AmbesaSqlClient"/> gives implements it.
/// </summary>
public interface ISessionDisconnection
{
    /// <summary>
    /// Raised once for each connection of the session that closes without the session closing it, on a thread of the pool. A session without state
    /// takes another connection on its next call, so it may be raised again.
    /// </summary>
    event EventHandler<SessionDisconnectedEventArgs>? Disconnected;

    /// <summary>Whether the connection the session holds is closed, for whoever subscribes after it happened.</summary>
    bool IsDisconnected { get; }
}

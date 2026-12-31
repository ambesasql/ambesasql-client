namespace AmbesaSql.Client.Sessions;

/// <summary>
/// What closed the connection of a session: the exception of the domain of the FAILURE of the server (57P05 by IdleTimeoutSeconds, 57P01 when the
/// session is terminated or the server stops) or of a cut (08006).
/// </summary>
public sealed class SessionDisconnectedEventArgs(AmbesaSqlException error) : EventArgs
{
    public AmbesaSqlException Error { get; } = error;
}

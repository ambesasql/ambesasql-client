namespace AmbesaSql.Client.Sessions;

/// <summary>
/// A request of the session still being read: the blocks of a QueryJsonStreamAsync, or a script read by parts for the ADO.NET provider. Another
/// call of the session first reads the rest of it into memory.
/// </summary>
internal interface IOpenStream
{
    Task ReadTheRestAsync();

    /// <summary>Ends it when the session is disposed between two calls; false when the connection cannot go back to the pool, and is closed.</summary>
    Task<bool> EndBeforeReturningAsync();
}

namespace AmbesaSql.Client.Sessions;

/// <summary>
/// The low-level side of a session of <see cref="AmbesaSqlClient"/>, which AmbesaSql.Data uses: the version the server gave, whether it is of the admin, and a script
/// read by parts, as the server sends it. Every session that <see cref="AmbesaSqlClient.OpenAsync(string?, bool, bool?)"/> gives implements it.
/// </summary>
public interface IRemoteScriptSession : IDatabaseSession
{
    string ServerVersion { get; }

    /// <summary>Whether the session is of the admin of the server, as the server says: its name may have been changed, so no program knows it by the name.</summary>
    bool IsAdmin { get; }

    /// <summary>
    /// Sends the script and gives its parts as they arrive; the session runs nothing else until the script is ended. With <paramref name="singleStatement"/> a
    /// text with more than one statement is refused and nothing of it runs; null is what the session says.
    /// </summary>
    Task<IRemoteScript> StartScriptAsync(string sql, object? parameters, CancellationToken cancellationToken, bool? singleStatement = null);
}

namespace AmbesaSql.Client.Sessions;

/// <summary>A script in course on a <see cref="IRemoteScriptSession"/>: its parts in order, CANCEL, and its end, also before its last part.</summary>
public interface IRemoteScript
{
    /// <summary>The next part, or null after the end of the script.</summary>
    Task<ScriptPart?> NextPartAsync();

    /// <summary>Sends CANCEL: the statement in course gives 57014 and the rest does not run.</summary>
    void Cancel();

    /// <summary>Reads and drops what remains, so that the session can run the next call.</summary>
    Task EndAsync();
}

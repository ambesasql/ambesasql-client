namespace AmbesaSql.Client.Sessions;

internal sealed class RemoteScript(RemoteDatabaseSession session, RemoteScriptStream stream) : IRemoteScript
{
    public Task<ScriptPart?> NextPartAsync() => session.NextPartAsync(stream);

    public void Cancel() => stream.Cancel();

    public Task EndAsync() => session.EndScriptAsync(stream);
}

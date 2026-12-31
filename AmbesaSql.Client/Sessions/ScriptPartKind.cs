namespace AmbesaSql.Client.Sessions;

/// <summary>What a part of a script read by parts is: the start of a statement, a block of its rows, or its end.</summary>
public enum ScriptPartKind
{
    StatementStarted,
    Rows,
    StatementEnded
}

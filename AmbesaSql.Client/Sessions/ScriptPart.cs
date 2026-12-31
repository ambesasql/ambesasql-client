namespace AmbesaSql.Client.Sessions;

/// <summary>
/// A part of a script read by parts: the STATEMENT of a statement, a block of its rows as the JSON
/// array of ROWS, or its end as the <see cref="SqlStatementResult"/> without rows, with its error rebuilt as locally.
/// </summary>
public sealed class ScriptPart
{
    private ScriptPart(ScriptPartKind kind, StatementStart? started, string? rows, SqlStatementResult? ended)
    {
        Kind = kind;
        Started = started;
        Rows = rows;
        Ended = ended;
    }

    public ScriptPartKind Kind { get; }

    public StatementStart? Started { get; }

    public string? Rows { get; }

    public SqlStatementResult? Ended { get; }

    internal static ScriptPart OfStart(StatementStart started) => new ScriptPart(ScriptPartKind.StatementStarted, started, null, null);

    internal static ScriptPart OfRows(string rows) => new ScriptPart(ScriptPartKind.Rows, null, rows, null);

    internal static ScriptPart OfEnd(SqlStatementResult ended) => new ScriptPart(ScriptPartKind.StatementEnded, null, null, ended);
}

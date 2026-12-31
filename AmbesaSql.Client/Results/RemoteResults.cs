namespace AmbesaSql.Client.Results;

/// <summary>
/// A script run remotely as ExecuteAsync gives it locally: one <see cref="SqlStatementResult"/> per statement, with its rows joined. A kind
/// the client does not know, of a newer engine, is Unrecognized, as the specification asks; a severity it does not know gives null, a fault of the protocol.
/// </summary>
internal static class RemoteResults
{
    public static IReadOnlyList<SqlStatementResult>? Of(ScriptResult script)
    {
        List<SqlStatementResult>? results = new List<SqlStatementResult>();
        int index = 0;
        while(results is not null && index < script.Statements.Count)
        {
            SqlStatementResult? result = Of(script.Statements[index]);
            if(result is null)
                results = null;
            else
                results.Add(result);
            index++;
        }
        return results;
    }

    /// <summary>The end of a statement of a script read by parts, without its rows, which came in their blocks; null with a severity it does not know.</summary>
    public static SqlStatementResult? OfEnd(StatementStart started, StatementEnd end) => Of(new StatementResult(started, null, end));

    private static SqlStatementResult? Of(StatementResult statement)
    {
        StatementEnd end = statement.End;
        SqlStatementError? error = end.Error is StatementError sent ? RemoteErrors.Of(sent) : null;
        return end.Error is null || error is not null
            ? new SqlStatementResult(end.Position, statement.Statement.Statement, KindOf(end.Kind), end.Succeeded, end.Message, end.AffectedRows, end.InsertedIds,
                statement.RowsJson, error) { OutputNames = end.OutputNames, ResultSet = statement.Statement.ResultSet, Conditions = ConditionsOf(end.Conditions) }
            : null;
    }

    private static IReadOnlyList<SqlStatementCondition> ConditionsOf(IReadOnlyList<StatementCondition>? sent) =>
        sent is null || sent.Count == 0
            ? Array.Empty<SqlStatementCondition>()
            : sent.Select(condition => new SqlStatementCondition(condition.SqlState, condition.Message)).ToList();

    private static SqlStatementKind KindOf(string kind) =>
        Enum.TryParse(kind, ignoreCase: false, out SqlStatementKind known) && Enum.IsDefined(known) && !int.TryParse(kind, out _) ? known : SqlStatementKind.Unrecognized;
}

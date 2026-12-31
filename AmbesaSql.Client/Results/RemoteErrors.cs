namespace AmbesaSql.Client.Results;

/// <summary>
/// The error of a statement or of a BLOB as the protocol sends it, as the engine gives it locally. A severity the client does not know is
/// a fault of the protocol, because the specification fixes its five values: it gives null, and the connection is closed.
/// </summary>
internal static class RemoteErrors
{
    public static SqlStatementError? Of(StatementError sent)
    {
        bool severityIsKnown = Enum.TryParse(sent.Severity, ignoreCase: false, out AmbesaSqlErrorSeverity severity) && Enum.IsDefined(severity) && !int.TryParse(sent.Severity, out _);
        return severityIsKnown ? new SqlStatementError(sent.Type, sent.SqlState, severity, sent.Message) : null;
    }

    public static ServerConnectionException UnknownSeverity() =>
        new ServerConnectionException(FailureException.PROTOCOL_VIOLATION, "The server sent the error of a statement with a severity the client does not know.");
}

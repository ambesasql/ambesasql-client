using System.Net.Sockets;
using System.Security.Authentication;
using AmbesaSql.Client.ConnectionStrings;

namespace AmbesaSql.Client.Connections;

/// <summary>
/// The exceptions of the errors that are not of a statement: those of connecting, and each FAILURE by its
/// SQLSTATE. 57P01, 3D000 and 08004 are the exceptions that already exist, rebuilt with the message of the server.
/// </summary>
internal static class ConnectionErrors
{
    private const string CANNOT_CONNECT = "08001";

    public static bool IsOfConnecting(Exception failed) =>
        failed is SocketException or IOException or AuthenticationException or OperationCanceledException or FailureException;

    public static AmbesaSqlException OfConnecting(Exception failed, ClientSettings settings, ServerCertificateTrust trust, bool timedOut)
    {
        string server = $"{settings.Host}:{settings.Port}";
        return failed switch
        {
            _ when trust.Refused => new UntrustedCertificateException(settings.Host, trust.PresentedFingerprint),
            FailureException failure => OfFailure(failure.SqlState, failure.Message),
            OperationCanceledException when timedOut => new ServerConnectionException(CANNOT_CONNECT,
                $"The server {server} did not let the client in within {settings.Timeout.TotalSeconds:0} s (Timeout).", failed),
            AuthenticationException => new ServerConnectionException(CANNOT_CONNECT, $"TLS with the server {server} failed: {failed.Message}", failed),
            _ => new ServerConnectionException(CANNOT_CONNECT, $"The client cannot connect to the server {server}: {failed.Message}", failed)
        };
    }

    /// <summary>A connection cut while a request runs.</summary>
    public static ServerConnectionException OfCut(Exception cut) =>
        new ServerConnectionException(FailureException.CONNECTION_FAILURE, $"The connection with the server was cut: {cut.Message}", cut);

    public static AmbesaSqlException OfFailure(string sqlState, string message) => sqlState switch
    {
        "28P01" or "28000" => new AuthenticationFailedException(sqlState, message),
        "53300" => new TooManyConnectionsException(message),
        "57P01" => Rebuilt(nameof(SessionTerminatedException), sqlState, AmbesaSqlErrorSeverity.InvalidStatement, message),
        "3D000" => Rebuilt(nameof(DatabaseNotFoundException), sqlState, AmbesaSqlErrorSeverity.InvalidStatement, message),
        "08004" => Rebuilt(nameof(LicenseNotActivatedException), sqlState, AmbesaSqlErrorSeverity.DatabaseUnusable, message),
        "XX000" => new ServerInternalErrorException(message),
        _ => new ServerConnectionException(sqlState, message)
    };

    private static AmbesaSqlException Rebuilt(string type, string sqlState, AmbesaSqlErrorSeverity severity, string message) =>
        new SqlStatementError(type, sqlState, severity, message).ToException();
}

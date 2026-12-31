using System.Net;
using System.Net.Sockets;

namespace AmbesaSql.Client.ConnectionStrings;

/// <summary>
/// What a connection string says, read before connecting: an unknown key, the same key twice (also by its
/// alias), a value out of its rule or a required key that is missing is <see cref="InvalidConnectionStringException"/> (22023).
/// </summary>
public sealed class ClientSettings
{
    public const string DEFAULT_APPLICATION_NAME = "AmbesaSql.Client/1.0";
    private const int MAX_APPLICATION_NAME_LENGTH = 128;
    private const int MAX_TIMEOUT_SECONDS = 600;
    public const int DEFAULT_TIMEOUT_SECONDS = 15;

    public required string Host { get; init; }

    public int Port { get; init; } = FixedValues.DEFAULT_PORT;

    public string? Database { get; init; }

    public required string Username { get; init; }

    public required string Password { get; init; }

    public string ApplicationName { get; init; } = DEFAULT_APPLICATION_NAME;

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(DEFAULT_TIMEOUT_SECONDS);

    public string? CertificateFingerprint { get; init; }

    public PoolSettings Pool { get; init; } = PoolSettings.Default;

    /// <summary>Whether it signs in by the admin entry of the server, without a database and outside the pool.</summary>
    public bool AdminEntry { get; init; }

    /// <summary>Whether every connection is read only: HELLO asks for it, and the client closes a connection whose WELCOME does not confirm it.</summary>
    public bool ReadOnly { get; init; }

    /// <summary>Whether each command admits one statement: a text with more is 42601 and nothing of it runs. A command or a session may say otherwise in the code, never in the SQL.</summary>
    public bool SingleStatement { get; init; }

    public static ClientSettings Parse(string connectionString)
    {
        Dictionary<string, string> values = new Dictionary<string, string>();
        foreach(KeyValuePair<string, string> pair in ConnectionStringPairs.Read(connectionString ?? string.Empty))
        {
            string key = ConnectionStringKeys.NameOf(pair.Key)
                ?? throw new InvalidConnectionStringException(pair.Key, $"The connection string has the key '{pair.Key.Trim()}', which the client does not know; "
                    + $"its keys are {ConnectionStringKeys.AllNames}.");
            if(!values.TryAdd(key, pair.Value))
                throw new InvalidConnectionStringException(key, $"The connection string gives {key} twice (also by its alias: {ConnectionStringKeys.AliasesOf(key)}); give it once.");
        }
        bool adminEntry = AdminEntrySetting.Read(values);
        PoolSettings pool = PoolSettings.Read(values);
        return new ClientSettings
        {
            Host = HostOf(Required(values, ConnectionStringKeys.HOST)),
            Port = values.TryGetValue(ConnectionStringKeys.PORT, out string? port) ? ConnectionStringNumbers.Of(ConnectionStringKeys.PORT, port, 1, IPEndPoint.MaxPort) : FixedValues.DEFAULT_PORT,
            Database = values.GetValueOrDefault(ConnectionStringKeys.DATABASE) is { Length: > 0 } database ? database : null,
            Username = Required(values, ConnectionStringKeys.USERNAME),
            Password = Required(values, ConnectionStringKeys.PASSWORD),
            ApplicationName = values.TryGetValue(ConnectionStringKeys.APPLICATION_NAME, out string? applicationName) ? ApplicationNameOf(applicationName) : DEFAULT_APPLICATION_NAME,
            Timeout = TimeSpan.FromSeconds(values.TryGetValue(ConnectionStringKeys.TIMEOUT, out string? timeout)
                ? ConnectionStringNumbers.Of(ConnectionStringKeys.TIMEOUT, timeout, 1, MAX_TIMEOUT_SECONDS) : DEFAULT_TIMEOUT_SECONDS),
            CertificateFingerprint = values.TryGetValue(ConnectionStringKeys.CERTIFICATE_FINGERPRINT, out string? fingerprint) ? FingerprintOf(fingerprint) : null,
            Pool = pool with { Pooling = pool.Pooling && !adminEntry },
            AdminEntry = adminEntry,
            ReadOnly = ConnectionStringBooleans.Of(values, ConnectionStringKeys.READ_ONLY),
            SingleStatement = ConnectionStringBooleans.Of(values, ConnectionStringKeys.SINGLE_STATEMENT)
        };
    }

    private static string Required(Dictionary<string, string> values, string name) =>
        values.TryGetValue(name, out string? value) && value.Length > 0 ? value
            : throw new InvalidConnectionStringException(name, $"The connection string needs {name}.");

    private static string HostOf(string host)
    {
        bool isIPv6 = IPAddress.TryParse(host, out IPAddress? address) && address.AddressFamily == AddressFamily.InterNetworkV6;
        if(host.Contains(',') || (host.Contains(':') && !isIPv6))
            throw new InvalidConnectionStringException(ConnectionStringKeys.HOST, $"{ConnectionStringKeys.HOST} is only the name or the address of the server: give its port in {ConnectionStringKeys.PORT}.");
        return host;
    }

    private static string ApplicationNameOf(string name) =>
        name.Length <= MAX_APPLICATION_NAME_LENGTH && !name.Any(char.IsControl) ? name
            : throw new InvalidConnectionStringException(ConnectionStringKeys.APPLICATION_NAME,
                $"{ConnectionStringKeys.APPLICATION_NAME} has at most {MAX_APPLICATION_NAME_LENGTH} characters, none of them a control character.");

    private static string FingerprintOf(string fingerprint) =>
        fingerprint.Length == 64 && fingerprint.All(char.IsAsciiHexDigit) ? fingerprint
            : throw new InvalidConnectionStringException(ConnectionStringKeys.CERTIFICATE_FINGERPRINT,
                $"{ConnectionStringKeys.CERTIFICATE_FINGERPRINT} is the SHA-256 of the certificate of the server: 64 hexadecimal digits without separators, as the server writes it in its log.");
}

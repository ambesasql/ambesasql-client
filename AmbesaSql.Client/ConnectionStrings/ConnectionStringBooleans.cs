namespace AmbesaSql.Client.ConnectionStrings;

/// <summary>The keys that are true or false, and false when they are not written: Admin Entry, Read Only and Single Statement.</summary>
public static class ConnectionStringBooleans
{
    public static bool Of(IReadOnlyDictionary<string, string> values, string name) =>
        values.TryGetValue(name, out string? written) && (bool.TryParse(written.Trim(), out bool value) ? value
            : throw new InvalidConnectionStringException(name, $"{name} is true or false."));
}

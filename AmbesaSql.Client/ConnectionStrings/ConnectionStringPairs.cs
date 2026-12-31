using System.Data.Common;
using System.Text;

namespace AmbesaSql.Client.ConnectionStrings;

/// <summary>
/// The key and value of each part of a connection string, in order and with the repeated ones, which DbConnectionStringBuilder would
/// replace in silence: the text is cut at each ';' outside a quoted value, and each part is read by its own DbConnectionStringBuilder,
/// with the quotes and escapes of ADO.NET. A part that does not read names only its key, never its value, which may be the password.
/// </summary>
public static class ConnectionStringPairs
{
    public static List<KeyValuePair<string, string>> Read(string connectionString)
    {
        List<KeyValuePair<string, string>> pairs = new List<KeyValuePair<string, string>>();
        foreach(string part in PartsOf(connectionString).Where(part => part.Trim().Length > 0))
            pairs.Add(PairOf(part));
        return pairs;
    }

    private static KeyValuePair<string, string> PairOf(string part)
    {
        string key = part.Split('=')[0].Trim();
        KeyValuePair<string, string>? pair = null;
        try
        {
            DbConnectionStringBuilder builder = new DbConnectionStringBuilder { ConnectionString = part };
            foreach(string read in builder.Keys)
                pair = new KeyValuePair<string, string>(key, builder[read]?.ToString() ?? string.Empty);
        }
        catch(ArgumentException)
        {
            pair = null;
        }
        return pair is KeyValuePair<string, string> found && key.Length > 0
            ? found
            : throw new InvalidConnectionStringException(key.Length == 0 ? null : key, key.Length == 0
                ? "A part of the connection string has no key: write each one as Key=value, separated by ';'."
                : $"The connection string cannot be read at the key '{key}': write it as {key}=value, with quotes around a value that has ';' or quotes.");
    }

    private static IEnumerable<string> PartsOf(string connectionString)
    {
        StringBuilder part = new StringBuilder();
        char? quote = null;
        bool atValueStart = false;
        for(int index = 0; index < connectionString.Length; index++)
        {
            char character = connectionString[index];
            if(quote is char open)
            {
                bool doubled = character == open && index + 1 < connectionString.Length && connectionString[index + 1] == open;
                if(doubled)
                    part.Append(character);
                else if(character == open)
                    quote = null;
                if(doubled)
                    index++;
            }
            else if(atValueStart && character is '\'' or '"')
                quote = character;
            else if(character == ';')
            {
                yield return part.ToString();
                part.Clear();
            }
            atValueStart = (atValueStart && char.IsWhiteSpace(character)) || (quote is null && character == '=');
            if(character != ';' || quote is not null)
                part.Append(character);
        }
        yield return part.ToString();
    }
}

using System.Globalization;

namespace AmbesaSql.Client.ConnectionStrings;

/// <summary>A whole number of the connection string within its rule, or <see cref="InvalidConnectionStringException"/> naming its key.</summary>
internal static class ConnectionStringNumbers
{
    public static int Of(string name, string written, int least, int most) =>
        int.TryParse(written, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number >= least && number <= most ? number
            : throw new InvalidConnectionStringException(name, $"{name} is a whole number from {least} to {most}.");
}

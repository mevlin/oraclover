namespace Oraclover;

internal static class OracleIdentifier
{
    public static string Quote(string identifier) =>
        "\"" + identifier.Replace("\"", "\"\"") + "\"";
}

using System;
using System.Globalization;

namespace Oraclover;

internal static class CsvValue
{
    public static string Escape(object? value)
    {
        string text = value == null || value == DBNull.Value
            ? ""
            : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";

        if (StartsWithSpreadsheetFormula(text))
        {
            text = "'" + text;
        }

        return $"\"{text.Replace("\"", "\"\"")}\"";
    }

    private static bool StartsWithSpreadsheetFormula(string value)
    {
        foreach (char character in value)
        {
            if (char.IsWhiteSpace(character) || char.IsControl(character))
            {
                continue;
            }

            return character is '=' or '+' or '-' or '@';
        }

        return false;
    }
}

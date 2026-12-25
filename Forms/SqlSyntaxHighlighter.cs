using System;
using System.Collections.Generic;

namespace Oraclover;

internal enum SqlHighlightKind
{
    Keyword,
    String,
    Comment
}

internal readonly record struct SqlHighlightSpan(int Start, int Length, SqlHighlightKind Kind);

internal static class SqlSyntaxHighlighter
{
    private static readonly HashSet<string> Keywords = new HashSet<string>(
        StringComparer.OrdinalIgnoreCase)
    {
        "ALL", "ALTER", "AND", "ANY", "AS", "ASC", "BEGIN", "BETWEEN", "BY",
        "CASE", "CAST", "CHECK", "COLUMN", "COMMIT", "CONNECT", "CONSTRAINT",
        "CREATE", "CROSS", "CURRENT", "DATE", "DEFAULT", "DELETE", "DESC",
        "DISTINCT", "DROP", "ELSE", "END", "EXCEPTION", "EXISTS", "FETCH",
        "FOR", "FROM", "FULL", "GRANT", "GROUP", "HAVING", "IN", "INDEX",
        "INNER", "INSERT", "INTERSECT", "INTO", "IS", "JOIN", "LEFT", "LIKE",
        "MERGE", "MINUS", "NOT", "NULL", "OFFSET", "ON", "OR", "ORDER", "OUTER",
        "PARTITION", "PRIMARY", "PROCEDURE", "RETURN", "RETURNING", "RIGHT",
        "ROLLBACK", "ROW", "ROWS", "SELECT", "SET", "START", "TABLE", "THEN",
        "TRIGGER", "TRUNCATE", "UNION", "UNIQUE", "UPDATE", "USING", "VALUES",
        "VIEW", "WHEN", "WHERE", "WITH"
    };

    internal static List<SqlHighlightSpan> GetSpans(string sql)
    {
        List<SqlHighlightSpan> spans = new List<SqlHighlightSpan>();
        int i = 0;
        while (i < sql.Length)
        {
            int start = i;
            if (sql[i] == '-' && i + 1 < sql.Length && sql[i + 1] == '-')
            {
                i += 2;
                while (i < sql.Length && sql[i] != '\r' && sql[i] != '\n') i++;
                spans.Add(new SqlHighlightSpan(start, i - start, SqlHighlightKind.Comment));
            }
            else if (sql[i] == '/' && i + 1 < sql.Length && sql[i + 1] == '*')
            {
                i += 2;
                while (i + 1 < sql.Length && !(sql[i] == '*' && sql[i + 1] == '/')) i++;
                i = i + 1 < sql.Length ? i + 2 : sql.Length;
                spans.Add(new SqlHighlightSpan(start, i - start, SqlHighlightKind.Comment));
            }
            else if (IsAlternativeQuoteStart(sql, i, out int quoteIndex))
            {
                char open = sql[quoteIndex + 1];
                char close = open switch { '[' => ']', '{' => '}', '(' => ')', '<' => '>', _ => open };
                i = quoteIndex + 2;
                while (i + 1 < sql.Length && !(sql[i] == close && sql[i + 1] == '\'')) i++;
                i = i + 1 < sql.Length ? i + 2 : sql.Length;
                spans.Add(new SqlHighlightSpan(start, i - start, SqlHighlightKind.String));
            }
            else if (sql[i] == '\'' ||
                ((sql[i] == 'n' || sql[i] == 'N') && i + 1 < sql.Length && sql[i + 1] == '\''))
            {
                if (sql[i] != '\'') i++;
                i = SkipQuoted(sql, i, '\'');
                spans.Add(new SqlHighlightSpan(start, i - start, SqlHighlightKind.String));
            }
            else if (sql[i] == '"')
            {
                i = SkipQuoted(sql, i, '"');
            }
            else if (sql[i] == ':' && i + 1 < sql.Length &&
                (IsIdentifierCharacter(sql[i + 1]) || sql[i + 1] == '"'))
            {
                i++;
                if (sql[i] == '"')
                    i = SkipQuoted(sql, i, '"');
                else
                    while (i < sql.Length && IsIdentifierCharacter(sql[i])) i++;
            }
            else if (IsIdentifierCharacter(sql[i]))
            {
                while (i < sql.Length && IsIdentifierCharacter(sql[i])) i++;
                if (Keywords.Contains(sql.Substring(start, i - start)))
                    spans.Add(new SqlHighlightSpan(start, i - start, SqlHighlightKind.Keyword));
            }
            else
            {
                i++;
            }
        }
        return spans;
    }

    private static bool IsIdentifierCharacter(char value) =>
        char.IsLetterOrDigit(value) || value is '_' or '$' or '#';

    private static bool IsAlternativeQuoteStart(string sql, int index, out int quoteIndex)
    {
        quoteIndex = index + ((sql[index] == 'n' || sql[index] == 'N') ? 2 : 1);
        int qIndex = quoteIndex - 1;
        return qIndex < sql.Length &&
            (sql[qIndex] == 'q' || sql[qIndex] == 'Q') &&
            quoteIndex + 1 < sql.Length &&
            sql[quoteIndex] == '\'' && !char.IsWhiteSpace(sql[quoteIndex + 1]);
    }

    private static int SkipQuoted(string sql, int index, char quote)
    {
        index++;
        while (index < sql.Length)
        {
            if (sql[index++] != quote) continue;
            if (index >= sql.Length || sql[index] != quote) break;
            index++;
        }
        return index;
    }
}

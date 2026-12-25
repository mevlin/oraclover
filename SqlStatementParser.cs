using System;

namespace Oraclover;

public enum SqlStatementKind
{
    Query,
    Dml,
    Ddl,
    TransactionControl
}

internal static class SqlStatementParser
{
    public static string Normalize(string input)
    {
        string statement = input.Trim();
        if (statement.Length == 0)
        {
            throw new InvalidOperationException("Enter a SQL statement first.");
        }

        if (statement.EndsWith(";", StringComparison.Ordinal))
        {
            statement = statement.Substring(0, statement.Length - 1).TrimEnd();
        }

        return statement;
    }

    public static SqlStatementKind Classify(string statement)
    {
        string keyword = GetFirstKeyword(statement);
        return keyword switch
        {
            "SELECT" or "WITH" => SqlStatementKind.Query,
            "INSERT" or "UPDATE" or "DELETE" or "MERGE" => SqlStatementKind.Dml,
            "CREATE" or "ALTER" or "DROP" or "TRUNCATE" or "RENAME" or
            "COMMENT" or "GRANT" or "REVOKE" or "ANALYZE" or "FLASHBACK" or "PURGE"
                => SqlStatementKind.Ddl,
            "COMMIT" or "ROLLBACK" => SqlStatementKind.TransactionControl,
            _ => throw new InvalidOperationException(
                $"The statement type '{keyword}' is not supported by this worksheet.")
        };
    }

    private static string GetFirstKeyword(string statement)
    {
        int index = 0;
        while (index < statement.Length)
        {
            while (index < statement.Length && char.IsWhiteSpace(statement[index])) index++;

            if (index + 1 < statement.Length && statement[index] == '-' && statement[index + 1] == '-')
            {
                index += 2;
                while (index < statement.Length && statement[index] != '\n') index++;
                continue;
            }

            if (index + 1 < statement.Length && statement[index] == '/' && statement[index + 1] == '*')
            {
                int endComment = statement.IndexOf("*/", index + 2, StringComparison.Ordinal);
                if (endComment < 0)
                {
                    throw new InvalidOperationException("The SQL contains an unclosed block comment.");
                }

                index = endComment + 2;
                continue;
            }

            break;
        }

        int start = index;
        while (index < statement.Length &&
            (char.IsLetter(statement[index]) || statement[index] == '_'))
        {
            index++;
        }

        if (start == index)
        {
            throw new InvalidOperationException("The statement must start with a SQL keyword.");
        }

        return statement.Substring(start, index - start).ToUpperInvariant();
    }
}

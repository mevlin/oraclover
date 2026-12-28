using System;
using System.Collections.Generic;

namespace Oraclover;

internal readonly record struct SqlStatementSpan(int Start, int End, string Text);

public enum SqlStatementKind
{
    Query,
    Dml,
    Ddl,
    TransactionControl
}

internal static class SqlStatementParser
{
    public static List<SqlStatementSpan> Split(string input)
    {
        List<SqlStatementSpan> statements = new List<SqlStatementSpan>();
        int segmentStart = 0;
        while (segmentStart < input.Length)
        {
            int semicolon = FindTopLevelSemicolon(input, segmentStart);
            int end = semicolon < 0 ? input.Length : semicolon;
            string segment = input.Substring(segmentStart, end - segmentStart);
            if (!ContainsOnlyWhitespaceOrSqlComments(segment))
            {
                int start = segmentStart + FindFirstCodeCharacter(segment);
                statements.Add(new SqlStatementSpan(start, semicolon < 0 ? end : end + 1,
                    segment.Trim()));
            }
            if (semicolon < 0) break;
            segmentStart = semicolon + 1;
        }
        return statements;
    }

    public static string Normalize(string input)
    {
        string statement = input.Trim();
        if (statement.Length == 0)
        {
            throw new InvalidOperationException("Enter a SQL statement first.");
        }

        int semicolon = FindTopLevelSemicolon(statement);
        if (semicolon < 0)
        {
            return statement;
        }

        if (!ContainsOnlyWhitespaceOrSqlComments(statement.Substring(semicolon + 1)))
        {
            throw new InvalidOperationException(
                "Run one SQL statement at a time. Separate statements with Commit or Rollback where required.");
        }

        return statement.Substring(0, semicolon).TrimEnd();
    }

    public static SqlStatementKind Classify(string statement)
    {
        int index = 0;
        string keyword = GetNextKeyword(statement, ref index);
        if (keyword.Length == 0)
            throw new InvalidOperationException("The statement must start with a SQL keyword.");
        if (keyword == "CREATE")
        {
            string next = GetNextKeyword(statement, ref index);
            if (next == "OR" && GetNextKeyword(statement, ref index) == "REPLACE")
                next = GetNextKeyword(statement, ref index);
            if (next is "EDITIONABLE" or "NONEDITIONABLE")
                next = GetNextKeyword(statement, ref index);
            if (next is "PROCEDURE" or "FUNCTION" or "PACKAGE" or "TRIGGER" or "JAVA" ||
                (next == "TYPE" && GetNextKeyword(statement, ref index) == "BODY"))
                throw new InvalidOperationException(
                    "PL/SQL and Java source scripts are not supported by this worksheet.");
        }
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

    private static int FindTopLevelSemicolon(string statement, int start = 0)
    {
        bool inSingleQuote = false;
        bool inDoubleQuote = false;

        for (int index = start; index < statement.Length; index++)
        {
            char current = statement[index];

            if (inSingleQuote)
            {
                if (current == '\'' )
                {
                    if (index + 1 < statement.Length && statement[index + 1] == '\'')
                    {
                        index++;
                    }
                    else
                    {
                        inSingleQuote = false;
                    }
                }
                continue;
            }

            if (inDoubleQuote)
            {
                if (current == '"')
                {
                    if (index + 1 < statement.Length && statement[index + 1] == '"')
                    {
                        index++;
                    }
                    else
                    {
                        inDoubleQuote = false;
                    }
                }
                continue;
            }

            if (current == '-' && index + 1 < statement.Length &&
                statement[index + 1] == '-')
            {
                index += 2;
                while (index < statement.Length && statement[index] is not '\r' and not '\n')
                {
                    index++;
                }
                continue;
            }

            if ((current == 'q' || current == 'Q') &&
                index + 2 < statement.Length &&
                statement[index + 1] == '\'')
            {
                char openingDelimiter = statement[index + 2];
                char closingDelimiter = openingDelimiter switch
                {
                    '[' => ']',
                    '(' => ')',
                    '{' => '}',
                    '<' => '>',
                    _ => openingDelimiter
                };
                int endQuote = statement.IndexOf(
                    $"{closingDelimiter}'",
                    index + 3,
                    StringComparison.Ordinal);
                if (endQuote < 0)
                {
                    return -1;
                }
                index = endQuote + 1;
                continue;
            }

            if (current == '/' && index + 1 < statement.Length &&
                statement[index + 1] == '*')
            {
                int endComment = statement.IndexOf("*/", index + 2, StringComparison.Ordinal);
                if (endComment < 0)
                {
                    return -1;
                }
                index = endComment + 1;
                continue;
            }

            if (current == '\'')
            {
                inSingleQuote = true;
            }
            else if (current == '"')
            {
                inDoubleQuote = true;
            }
            else if (current == ';')
            {
                return index;
            }
        }

        return -1;
    }

    private static int FindFirstCodeCharacter(string text)
    {
        int index = 0;
        while (index < text.Length)
        {
            if (char.IsWhiteSpace(text[index])) { index++; continue; }
            if (index + 1 < text.Length && text[index] == '-' && text[index + 1] == '-')
            {
                index += 2;
                while (index < text.Length && text[index] is not '\r' and not '\n') index++;
                continue;
            }
            if (index + 1 < text.Length && text[index] == '/' && text[index + 1] == '*')
            {
                int end = text.IndexOf("*/", index + 2, StringComparison.Ordinal);
                if (end < 0) return index;
                index = end + 2;
                continue;
            }
            break;
        }
        return index;
    }

    private static bool ContainsOnlyWhitespaceOrSqlComments(string text)
    {
        int index = 0;
        while (index < text.Length)
        {
            while (index < text.Length && char.IsWhiteSpace(text[index]))
            {
                index++;
            }

            if (index >= text.Length)
            {
                return true;
            }

            if (index + 1 < text.Length && text[index] == '-' && text[index + 1] == '-')
            {
                index += 2;
                while (index < text.Length && text[index] is not '\r' and not '\n')
                {
                    index++;
                }
                continue;
            }

            if (index + 1 < text.Length && text[index] == '/' && text[index + 1] == '*')
            {
                int endComment = text.IndexOf("*/", index + 2, StringComparison.Ordinal);
                if (endComment < 0)
                {
                    return false;
                }
                index = endComment + 2;
                continue;
            }

            return false;
        }

        return true;
    }

    private static string GetNextKeyword(string statement, ref int index)
    {
        while (index < statement.Length)
        {
            while (index < statement.Length && char.IsWhiteSpace(statement[index])) index++;

            if (index + 1 < statement.Length && statement[index] == '-' && statement[index + 1] == '-')
            {
                index += 2;
                while (index < statement.Length && statement[index] is not '\r' and not '\n') index++;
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
            return "";

        return statement.Substring(start, index - start).ToUpperInvariant();
    }
}

namespace Oraclover.Tests;

public class SqlStatementParserTests
{
    [Theory]
    [InlineData("SELECT * FROM employees", SqlStatementKind.Query)]
    [InlineData("  /* lead comment */ WITH x AS (SELECT 1 FROM dual) SELECT * FROM x;", SqlStatementKind.Query)]
    [InlineData("-- comment\nUPDATE employees SET name = 'Ada'", SqlStatementKind.Dml)]
    [InlineData("insert into employees (name) values ('Ada')", SqlStatementKind.Dml)]
    [InlineData("DELETE FROM employees", SqlStatementKind.Dml)]
    [InlineData("MERGE INTO employees e USING dual d ON (1=0)", SqlStatementKind.Dml)]
    [InlineData("CREATE TABLE test_table (id NUMBER)", SqlStatementKind.Ddl)]
    [InlineData("/* before */ -- more\n DROP TABLE test_table", SqlStatementKind.Ddl)]
    [InlineData("COMMIT", SqlStatementKind.TransactionControl)]
    [InlineData("ROLLBACK", SqlStatementKind.TransactionControl)]
    public void ClassifiesSupportedStatements(string sql, SqlStatementKind expected)
    {
        SqlStatementKind actual = SqlStatementParser.Classify(SqlStatementParser.Normalize(sql));

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void NormalizeRemovesWhitespaceAndTrailingSemicolon()
    {
        string normalized = SqlStatementParser.Normalize("  SELECT * FROM employees;  ");

        Assert.Equal("SELECT * FROM employees", normalized);
    }

    [Fact]
    public void NormalizeAllowsSemicolonsInsideStringLiterals()
    {
        string normalized = SqlStatementParser.Normalize(
            "INSERT INTO messages (body) VALUES ('hello; world')");

        Assert.Equal("INSERT INTO messages (body) VALUES ('hello; world')", normalized);
    }

    [Fact]
    public void NormalizeAllowsSemicolonsInsideOracleAlternativeQuotedStrings()
    {
        string normalized = SqlStatementParser.Normalize(
            "SELECT q'[hello; world]' FROM dual");

        Assert.Equal("SELECT q'[hello; world]' FROM dual", normalized);
    }

    [Fact]
    public void NormalizeRejectsMultipleStatements()
    {
        Assert.Throws<InvalidOperationException>(() =>
            SqlStatementParser.Normalize("SELECT 1 FROM dual; DELETE FROM employees"));
    }

    [Theory]
    [InlineData("SELECT 'it''s; fine' FROM dual; -- trailing comment",
        "SELECT 'it''s; fine' FROM dual")]
    [InlineData("SELECT \"semi;colon\" FROM dual; /* trailing comment */",
        "SELECT \"semi;colon\" FROM dual")]
    [InlineData("SELECT q'[don't; split]' FROM dual;",
        "SELECT q'[don't; split]' FROM dual")]
    public void NormalizePreservesQuotedSemicolonsAndRemovesTrailingComments(
        string input, string expected)
    {
        Assert.Equal(expected, SqlStatementParser.Normalize(input));
    }

    [Theory]
    [InlineData("SELECT 1 FROM dual; /* comment */ SELECT 2 FROM dual")]
    [InlineData("UPDATE employees SET name = 'Ada'; -- comment\n DELETE FROM employees")]
    public void RejectsAdditionalStatementsAfterComments(string input)
    {
        Assert.Throws<InvalidOperationException>(() => SqlStatementParser.Normalize(input));
    }

    [Theory]
    [InlineData("SELECT 1 FROM dual; -- comment\rDELETE FROM employees")]
    [InlineData("SELECT 1 FROM dual -- comment\r; DELETE FROM employees")]
    public void RejectsAdditionalStatementsAfterCarriageReturnLineComment(string input)
    {
        Assert.Throws<InvalidOperationException>(() => SqlStatementParser.Normalize(input));
    }

    [Fact]
    public void ClassifiesStatementAfterCarriageReturnLineComment()
    {
        string statement = SqlStatementParser.Normalize("-- comment\rSELECT 1 FROM dual");

        Assert.Equal(SqlStatementKind.Query, SqlStatementParser.Classify(statement));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("/* unterminated")]
    [InlineData("BEGIN NULL; END;")]
    public void RejectsInvalidOrUnsupportedStatements(string sql)
    {
        Assert.ThrowsAny<InvalidOperationException>(() =>
            SqlStatementParser.Classify(SqlStatementParser.Normalize(sql)));
    }
}

public class ThemeProfileTests
{
    [Fact]
    public void FallbackLightProfileHasSafeDefaults()
    {
        ThemeProfile profile = ThemeProfile.CreateFallbackLight();

        Assert.Equal(1, profile.SchemaVersion);
        Assert.Equal("#F3F4F6", profile.Background);
        Assert.Equal("Segoe UI", profile.FontFamily);
        Assert.Equal(9F, profile.FontSize);
    }

    [Fact]
    public void CopyCreatesIndependentProfile()
    {
        ThemeProfile original = ThemeProfile.CreateFallbackLight();

        ThemeProfile copy = original.Copy();
        copy.Background = "#000000";

        Assert.Equal("#F3F4F6", original.Background);
        Assert.Equal("#000000", copy.Background);
    }
}

public class ConnectionInputValidatorTests
{
    [Theory]
    [InlineData("ORCL", true)]
    [InlineData("prod.db_1", true)]
    [InlineData("service-name", true)]
    [InlineData("bad name", false)]
    [InlineData("bad/name", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ValidatesServiceNames(string? service, bool expected)
    {
        Assert.Equal(expected, ConnectionInputValidator.IsValidServiceName(service));
    }

    [Theory]
    [InlineData("localhost", true)]
    [InlineData("db.example.com", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("", false)]
    [InlineData("bad host/name", false)]
    public void ValidatesHosts(string? host, bool expected)
    {
        Assert.Equal(expected, ConnectionInputValidator.IsValidHost(host));
    }

    [Theory]
    [InlineData("1521", 1521, true)]
    [InlineData("1", 1, true)]
    [InlineData("65535", 65535, true)]
    [InlineData("0", 0, false)]
    [InlineData("65536", 65536, false)]
    [InlineData("abc", 0, false)]
    [InlineData("", 0, false)]
    public void ValidatesPorts(string? text, int expectedPort, bool expected)
    {
        bool actual = ConnectionInputValidator.IsValidPort(text, out int port);

        Assert.Equal(expected, actual);
        Assert.Equal(expectedPort, port);
    }
}

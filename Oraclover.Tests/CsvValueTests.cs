namespace Oraclover.Tests;

public class CsvValueTests
{
    [Theory]
    [InlineData(null, "\"\"")]
    [InlineData("plain", "\"plain\"")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("a\"b", "\"a\"\"b\"")]
    [InlineData("a\r\nb", "\"a\r\nb\"")]
    [InlineData("=1+1", "\"'=1+1\"")]
    [InlineData(" \t@formula", "\"' \t@formula\"")]
    [InlineData("-42", "\"'-42\"")]
    public void EscapesCsvValuesAndProtectsSpreadsheetFormulas(string? value, string expected)
    {
        Assert.Equal(expected, CsvValue.Escape(value));
    }

    [Fact]
    public void DatabaseNullIsEmpty()
    {
        Assert.Equal("\"\"", CsvValue.Escape(DBNull.Value));
    }
}

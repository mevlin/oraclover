using Oracle.ManagedDataAccess.Client;

namespace Oraclover.Tests;

public class BrowserBlobConflictTests
{
    [Fact]
    public void NullOriginalRequiresNullBlob()
    {
        using OracleCommand command = CreateCommand(null);

        Assert.Contains("AND \"PAYLOAD\" IS NULL", command.CommandText);
        Assert.Equal(2, command.Parameters.Count);
    }

    [Fact]
    public void EmptyOriginalRequiresNonNullEmptyBlob()
    {
        using OracleCommand command = CreateCommand(Array.Empty<byte>());

        Assert.Contains(
            "AND \"PAYLOAD\" IS NOT NULL AND DBMS_LOB.GETLENGTH(\"PAYLOAD\") = 0",
            command.CommandText);
        Assert.Equal(2, command.Parameters.Count);
    }

    [Fact]
    public void NonemptyOriginalRequiresMatchingLengthAndBytes()
    {
        byte[] original = { 1, 2, 3 };
        using OracleCommand command = CreateCommand(original);

        Assert.Contains("DBMS_LOB.GETLENGTH(\"PAYLOAD\") = :originalBlobLength", command.CommandText);
        Assert.Contains("DBMS_LOB.COMPARE(\"PAYLOAD\", :originalBlob) = 0", command.CommandText);
        Assert.Equal(3L, command.Parameters["originalBlobLength"].Value);
        Assert.Equal(original, Assert.IsType<byte[]>(command.Parameters["originalBlob"].Value));
        Assert.Equal(OracleDbType.Blob, command.Parameters["originalBlob"].OracleDbType);
        Assert.True(command.BindByName);
    }

    private static OracleCommand CreateCommand(byte[]? original) =>
        TableEditService.CreateBlobUpdateCommand(
            "T", "PAYLOAD",
            new RowLocator(
                new List<string> { "\"ID\" = :row_key" },
                new List<OracleParameter> { new OracleParameter("row_key", 1) }),
            new byte[] { 4, 5 }, original);
}

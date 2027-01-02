using System.Data;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover.Tests;

public class BrowserDeleteConflictTests
{
    [Fact]
    public void DeleteTargetChecksOriginalValuesIncludingNulls()
    {
        using DataTable table = new DataTable();
        table.Columns.Add("ID", typeof(int));
        table.Columns.Add("LABEL", typeof(string));
        table.Columns.Add("NOTE", typeof(string));
        DataRow row = table.Rows.Add(1, "original", DBNull.Value);
        table.AcceptChanges();
        row["LABEL"] = "staged edit";
        row.Delete();
        RowLocator key = new RowLocator(
            new List<string> { "\"ID\" = :key0" },
            new List<OracleParameter> { new OracleParameter("key0", 1) });
        Dictionary<string, string> types = new Dictionary<string, string>
        {
            ["ID"] = "NUMBER",
            ["LABEL"] = "VARCHAR2",
            ["NOTE"] = "VARCHAR2"
        };

        TableEditService.DeleteTarget target = TableEditService.CreateDeleteTarget(
            "T", key, row, types, null);

        Assert.Equal(new[]
        {
            "\"ID\" = :key0", "\"ID\" = :originalDelete1",
            "LENGTH(\"LABEL\") = LENGTH(:originalDelete2)",
            "NVL(UTL_RAW.CAST_TO_RAW(SUBSTR(\"LABEL\", 1, 200)), HEXTORAW('00')) = " +
            "NVL(UTL_RAW.CAST_TO_RAW(SUBSTR(:originalDelete2, 1, 200)), HEXTORAW('00'))",
            "\"NOTE\" IS NULL"
        }, target.Locator.WhereClauses);
        Assert.Equal("original", target.Locator.Parameters[2].Value);
    }

    [Theory]
    [InlineData("BLOB")]
    [InlineData("CLOB")]
    [InlineData("NCLOB")]
    [InlineData("LONG")]
    [InlineData("XMLTYPE")]
    [InlineData("NCHAR")]
    [InlineData("NVARCHAR2")]
    public void DeleteRejectsColumnsWithoutSafeComparison(string dataType)
    {
        Dictionary<string, string> types = new Dictionary<string, string>
        {
            ["ID"] = "NUMBER",
            ["CONTENT"] = dataType
        };

        InvalidOperationException error = Assert.Throws<InvalidOperationException>(
            () => TableEditService.EnsureDeleteSupported("T", types));
        Assert.Contains(dataType, error.Message);
    }

    [Fact]
    public void DeleteRejectsIncompleteColumnMetadata()
    {
        using DataTable table = new DataTable();
        table.Columns.Add("ID", typeof(int));
        table.Columns.Add("LABEL", typeof(string));
        DataRow row = table.Rows.Add(1, "original");
        table.AcceptChanges();
        row.Delete();
        RowLocator key = new RowLocator(new List<string>(), new List<OracleParameter>());
        Dictionary<string, string> types = new Dictionary<string, string> { ["ID"] = "NUMBER" };

        Assert.Throws<InvalidOperationException>(
            () => TableEditService.CreateDeleteTarget("T", key, row, types, null));
    }

    [Fact]
    public void DeleteUsesRowIdWithoutTreatingItAsADataColumn()
    {
        using DataTable table = new DataTable();
        table.Columns.Add("ROW_LOCATOR", typeof(string));
        table.Columns.Add("LABEL", typeof(string));
        DataRow row = table.Rows.Add("AAA", "before");
        table.AcceptChanges();
        row.Delete();
        RowLocator key = new RowLocator(
            new List<string> { "ROWIDTOCHAR(ROWID) = :rowId" },
            new List<OracleParameter> { new OracleParameter("rowId", "AAA") });

        TableEditService.DeleteTarget target = TableEditService.CreateDeleteTarget(
            "T", key, row, new Dictionary<string, string> { ["LABEL"] = "VARCHAR2" },
            "ROW_LOCATOR");

        Assert.Equal(3, target.Locator.WhereClauses.Count);
        Assert.Equal("ROWIDTOCHAR(ROWID) = :rowId", target.Locator.WhereClauses[0]);
        Assert.Equal("before", target.Locator.Parameters[1].Value);
    }
}

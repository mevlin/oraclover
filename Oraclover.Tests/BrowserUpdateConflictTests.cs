using System.Data;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover.Tests;

public class BrowserUpdateConflictTests
{
    [Fact]
    public void UpdateChecksOriginalValuesOfEditedColumns()
    {
        using DataTable table = new DataTable();
        table.Columns.Add("ID", typeof(int));
        table.Columns.Add("LABEL", typeof(string));
        table.Columns.Add("NOTE", typeof(string));
        DataRow row = table.Rows.Add(1, "original", DBNull.Value);
        table.AcceptChanges();
        row["LABEL"] = "new";
        row["NOTE"] = "added";

        using OracleCommand? command = TableEditService.CreateUpdateCommand(
            "T", new[] { "ID" }, null, row);

        Assert.NotNull(command);
        Assert.Equal(
            "UPDATE \"T\" SET \"LABEL\" = :value0, \"NOTE\" = :value1 " +
            "WHERE \"ID\" = :key2 AND \"LABEL\" = :original3 AND \"NOTE\" IS NULL",
            command.CommandText);
        Assert.True(command.BindByName);
        Assert.Equal("new", command.Parameters["value0"].Value);
        Assert.Equal("added", command.Parameters["value1"].Value);
        Assert.Equal(1, command.Parameters["key2"].Value);
        Assert.Equal("original", command.Parameters["original3"].Value);
    }

    [Fact]
    public void UpdateUsesRowIdAndOriginalValueWhenSettingColumnToNull()
    {
        using DataTable table = new DataTable();
        table.Columns.Add("ROW_LOCATOR", typeof(string));
        table.Columns.Add("LABEL", typeof(string));
        DataRow row = table.Rows.Add("AAA", "before");
        table.AcceptChanges();
        row["LABEL"] = DBNull.Value;

        using OracleCommand? command = TableEditService.CreateUpdateCommand(
            "T", Array.Empty<string>(), "ROW_LOCATOR", row);

        Assert.NotNull(command);
        Assert.Equal(
            "UPDATE \"T\" SET \"LABEL\" = :value0 " +
            "WHERE ROWIDTOCHAR(ROWID) = :rowId1 AND \"LABEL\" = :original2",
            command.CommandText);
        Assert.Equal("AAA", command.Parameters["rowId1"].Value);
        Assert.Equal("before", command.Parameters["original2"].Value);
    }
}

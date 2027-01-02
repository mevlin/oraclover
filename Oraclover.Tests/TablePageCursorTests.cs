using System.Data;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover.Tests;

public class TablePageCursorTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(500, 1)]
    [InlineData(501, 2)]
    [InlineData(1000, 2)]
    [InlineData(1001, 3)]
    public async Task PagesPreserveAllRowsAndReportExhaustion(int count, int pageCount)
    {
        using DataTable source = new DataTable();
        source.Columns.Add("ID", typeof(int));
        for (int i = 0; i < count; i++) source.Rows.Add(i);
        using var reader = source.CreateDataReader();
        using OracleConnection connection = new OracleConnection();
        using OracleCommand command = connection.CreateCommand();
        using TablePageCursor cursor = new TablePageCursor(reader, command, connection, 500);
        List<int> values = new List<int>();
        int pages = 0;
        do
        {
            using DataTable page = await cursor.ReadPageAsync(CancellationToken.None);
            pages++;
            Assert.InRange(page.Rows.Count, 0, 500);
            Assert.All(page.Rows.Cast<DataRow>(),
                row => Assert.Equal(DataRowState.Unchanged, row.RowState));
            values.AddRange(page.Rows.Cast<DataRow>().Select(row => (int)row["ID"]));
        }
        while (cursor.HasMoreRows);

        Assert.Equal(pageCount, pages);
        Assert.Equal(Enumerable.Range(0, count), values);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => cursor.ReadPageAsync(CancellationToken.None));
    }

    [Fact]
    public void AppendingDoesNotMarkFetchedRowsChangedOrDiscardStagedEdits()
    {
        using DataTable table = new DataTable();
        table.Columns.Add("ID", typeof(int));
        table.Columns.Add("LABEL", typeof(string));
        DataRow edited = table.Rows.Add(1, "before");
        DataRow deleted = table.Rows.Add(2, "delete");
        table.AcceptChanges();
        using ChangedRowsTracker tracker = new ChangedRowsTracker(table, () => { });
        using DataTable page = table.Clone();
        page.Rows.Add(3, "new page").AcceptChanges();

        TablePageCursor.AppendPage(table, page);
        Assert.False(tracker.HasChanges);
        Assert.Equal(DataRowState.Unchanged, table.Rows[2].RowState);

        edited["LABEL"] = "edited";
        deleted.Delete();
        DataRow added = table.Rows.Add(4, "staged");
        page.Clear();
        page.Rows.Add(5, "next page").AcceptChanges();
        TablePageCursor.AppendPage(table, page);

        Assert.True(tracker.HasChanges);
        Assert.Equal(DataRowState.Modified, edited.RowState);
        Assert.Equal("before", edited["LABEL", DataRowVersion.Original]);
        Assert.Equal(DataRowState.Deleted, deleted.RowState);
        Assert.Equal(DataRowState.Added, added.RowState);
        Assert.Equal(DataRowState.Unchanged, table.Rows[4].RowState);
    }

    [Fact]
    public async Task CancelledPageDoesNotReturnPartialRows()
    {
        using DataTable source = new DataTable();
        source.Columns.Add("ID", typeof(int));
        source.Rows.Add(1);
        using var reader = source.CreateDataReader();
        using OracleConnection connection = new OracleConnection();
        using OracleCommand command = connection.CreateCommand();
        using TablePageCursor cursor = new TablePageCursor(reader, command, connection, 500);
        using CancellationTokenSource cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => cursor.ReadPageAsync(cancellation.Token));
    }

    [Fact]
    public void FailedAppendRemovesRowsAlreadyImported()
    {
        using DataTable table = new DataTable();
        DataColumn id = table.Columns.Add("ID", typeof(int));
        table.PrimaryKey = new[] { id };
        table.Rows.Add(1).AcceptChanges();
        using ChangedRowsTracker tracker = new ChangedRowsTracker(table, () => { });
        using DataTable page = new DataTable();
        page.Columns.Add("ID", typeof(int));
        page.Rows.Add(2).AcceptChanges();
        page.Rows.Add(1).AcceptChanges();

        Assert.Throws<ConstraintException>(() => TablePageCursor.AppendPage(table, page));

        Assert.Single(table.Rows.Cast<DataRow>());
        Assert.Equal(1, table.Rows[0]["ID"]);
        Assert.False(tracker.HasChanges);
    }
}

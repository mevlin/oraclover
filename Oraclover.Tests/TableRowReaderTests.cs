using System.Data;

namespace Oraclover.Tests;

public class TableRowReaderTests
{
    [Theory]
    [InlineData(500, 500, 500, false)]
    [InlineData(501, 500, 500, true)]
    [InlineData(501, null, 501, false)]
    public async Task ReadPreservesRowsAndReportsWhenTheLimitIsExceeded(
        int inputCount, int? limit, int expectedCount, bool expectedHasMore)
    {
        using DataTable source = new DataTable();
        source.Columns.Add("ID", typeof(int));
        for (int i = 0; i < inputCount; i++) source.Rows.Add(i);
        using var reader = source.CreateDataReader();
        using DataTable result = new DataTable();

        var (fetchedRows, hasMoreRows) = await TableRowReader.ReadAsync(
            reader, result, limit, CancellationToken.None);

        Assert.Equal(expectedHasMore, hasMoreRows);
        Assert.Equal(expectedHasMore ? expectedCount + 1 : expectedCount, fetchedRows);
        Assert.Equal(expectedCount, result.Rows.Count);
        Assert.All(result.Rows.Cast<DataRow>(), row => Assert.Equal(DataRowState.Unchanged, row.RowState));
        Assert.Equal(Enumerable.Range(0, expectedCount), result.Rows.Cast<DataRow>().Select(row => (int)row["ID"]));
    }
}

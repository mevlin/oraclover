using System.Data;

namespace Oraclover.Tests;

public class WorksheetResultReaderTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(500, 1)]
    [InlineData(501, 2)]
    [InlineData(1000, 2)]
    [InlineData(1001, 3)]
    public void ReadsAllRowsInBoundedPages(int count, int expectedNonemptyPages)
    {
        using DataTable source = new DataTable();
        source.Columns.Add("ID", typeof(int));
        source.Columns.Add("VALUE", typeof(string));
        for (int i = 0; i < count; i++) source.Rows.Add(i, i % 2 == 0 ? DBNull.Value : "value");
        using IDataReader reader = source.CreateDataReader();
        WorksheetResultReader pages = new WorksheetResultReader(reader, 500);
        List<int> ids = new List<int>();
        int nonemptyPages = 0;

        do
        {
            using DataTable page = pages.ReadPage();
            Assert.InRange(page.Rows.Count, 0, 500);
            Assert.Equal(typeof(int), page.Columns["ID"]!.DataType);
            Assert.Equal(typeof(string), page.Columns["VALUE"]!.DataType);
            if (page.Rows.Count > 0) nonemptyPages++;
            foreach (DataRow row in page.Rows)
            {
                Assert.Equal((int)row["ID"] % 2 == 0 ? DBNull.Value : "value", row["VALUE"]);
            }
            ids.AddRange(page.Rows.Cast<DataRow>().Select(row => (int)row["ID"]));
        } while (pages.HasMoreRows);

        Assert.Equal(expectedNonemptyPages, nonemptyPages);
        Assert.Equal(Enumerable.Range(0, count), ids);
        Assert.False(reader.IsClosed);
        Assert.Throws<InvalidOperationException>(() => pages.ReadPage());
    }

    [Fact]
    public void AppendingPagePreservesEarlierRowsAndValues()
    {
        using DataTable source = new DataTable();
        source.Columns.Add("ID", typeof(int));
        source.Columns.Add("VALUE", typeof(string));
        for (int i = 0; i < 501; i++) source.Rows.Add(i, i == 500 ? DBNull.Value : "value");
        using IDataReader reader = source.CreateDataReader();
        WorksheetResultReader pages = new WorksheetResultReader(reader, 500);
        using DataTable results = pages.ReadPage();
        using DataTable next = pages.ReadPage();

        WorksheetResultReader.AppendPage(results, next);

        Assert.Equal(501, results.Rows.Count);
        Assert.Equal(Enumerable.Range(0, 501), results.Rows.Cast<DataRow>().Select(row => (int)row["ID"]));
        Assert.Equal(DBNull.Value, results.Rows[500]["VALUE"]);
        Assert.All(results.Rows.Cast<DataRow>(), row => Assert.Equal(DataRowState.Unchanged, row.RowState));
    }
}

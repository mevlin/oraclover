using System.Data;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;

namespace Oraclover.Tests;

public class TableListSortTests
{
    [Fact]
    public void SortingAndStatisticsPreserveSelectionAndRespectSearch()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                using DatabaseBrowserForm browser = DatabaseBrowserForm.CreateDemo(() => { }, () => { });
                ListBox list = Field<ListBox>(browser, "lstTables");
                ComboBox sort = Field<ComboBox>(browser, "cmbTableSort");
                TextBox search = Field<TextBox>(browser, "txtSearch");
                Panel sortPanel = Field<Panel>(browser, "tableSortPanel");
                Label sortLabel = Field<Label>(browser, "lblTableSort");
                sortPanel.Parent!.PerformLayout();
                sortPanel.PerformLayout();
                Assert.True(sortPanel.Bottom <= list.Top,
                    $"Sort panel: {sortPanel.Bounds}; list: {list.Bounds}");
                Assert.True(sortLabel.Right <= sort.Left);
                Assert.True(sort.Width >= 100);
                Assert.Equal(new[] { "CUSTOMERS", "ORDERS", "PRODUCTS" }, Names(list));

                sort.SelectedIndex = 1;
                Assert.Equal(new[] { "PRODUCTS", "ORDERS", "CUSTOMERS" }, Names(list));
                Assert.Equal("CUSTOMERS", SelectedName(list));
                sort.SelectedIndex = 2;
                Assert.Equal(new[] { "ORDERS", "CUSTOMERS", "PRODUCTS" }, Names(list));

                list.SelectedIndex = 0;
                DataTable current = Field<DataTable>(browser, "currentTable");
                current.Rows[0]["STATUS"] = "EDITED";
                browser.UpdateTableListStatistics(0,
                    new Dictionary<string, DatabaseBrowserForm.TableStatistics>
                    {
                        ["CUSTOMERS"] = new(null, 200),
                        ["ORDERS"] = new(20, 100),
                        ["PRODUCTS"] = new(6, 0)
                    },
                    failed: false);
                Assert.Equal(new[] { "ORDERS", "PRODUCTS", "CUSTOMERS" }, Names(list));
                Assert.Equal("ORDERS", SelectedName(list));
                Assert.Same(current, Field<DataTable>(browser, "currentTable"));
                Assert.Equal(DataRowState.Modified, current.Rows[0].RowState);

                sort.SelectedIndex = 3;
                Assert.Equal(new[] { "PRODUCTS", "ORDERS", "CUSTOMERS" }, Names(list));
                sort.SelectedIndex = 4;
                Assert.Equal(new[] { "CUSTOMERS", "ORDERS", "PRODUCTS" }, Names(list));
                sort.SelectedIndex = 5;
                Assert.Equal(new[] { "PRODUCTS", "ORDERS", "CUSTOMERS" }, Names(list));
                Assert.Equal("ORDERS", SelectedName(list));

                search.Text = "od";
                Assert.Equal(new[] { "PRODUCTS" }, Names(list));
                Assert.Null(list.SelectedItem);
                search.Clear();
                Assert.Equal("ORDERS", SelectedName(list));
                Assert.Same(current, Field<DataTable>(browser, "currentTable"));
                current.RejectChanges();
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public void MissingStatisticsSortLastInBothDirectionsAndTiesUseName()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                using DatabaseBrowserForm browser = DatabaseBrowserForm.CreateDemo(() => { }, () => { });
                ListBox list = Field<ListBox>(browser, "lstTables");
                ComboBox sort = Field<ComboBox>(browser, "cmbTableSort");
                browser.UpdateTableListStatistics(0,
                    new Dictionary<string, DatabaseBrowserForm.TableStatistics>
                    {
                        ["CUSTOMERS"] = new(null, 10),
                        ["ORDERS"] = new(5, 10),
                        ["PRODUCTS"] = new(5, 10)
                    },
                    failed: false);

                sort.SelectedIndex = 2;
                Assert.Equal(new[] { "ORDERS", "PRODUCTS", "CUSTOMERS" }, Names(list));
                sort.SelectedIndex = 3;
                Assert.Equal(new[] { "ORDERS", "PRODUCTS", "CUSTOMERS" }, Names(list));
                browser.UpdateTableListStatistics(0,
                    new Dictionary<string, DatabaseBrowserForm.TableStatistics>(), failed: true);
                sort.SelectedIndex = 4;
                Assert.Equal(new[] { "CUSTOMERS", "ORDERS", "PRODUCTS" }, Names(list));
                sort.SelectedIndex = 5;
                Assert.Equal(new[] { "CUSTOMERS", "ORDERS", "PRODUCTS" }, Names(list));
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static T Field<T>(DatabaseBrowserForm browser, string name) =>
        (T)typeof(DatabaseBrowserForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(browser)!;

    private static string[] Names(ListBox list) =>
        list.Items.Cast<DatabaseBrowserForm.TableListEntry>()
            .Select(entry => entry.TableName).ToArray();

    private static string? SelectedName(ListBox list) =>
        (list.SelectedItem as DatabaseBrowserForm.TableListEntry)?.TableName;
}

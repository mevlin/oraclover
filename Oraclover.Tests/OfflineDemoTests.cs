using System.Data;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;

namespace Oraclover.Tests;

public class OfflineDemoTests
{
    [Fact]
    public void DemoTablesAreIndependentAndHaveColumnMetadata()
    {
        foreach (string name in DemoData.TableNames)
        {
            using DataTable first = DemoData.CreateTable(name);
            using DataTable second = DemoData.CreateTable(name);
            using DataTable metadata = DemoData.CreateColumnMetadata(first);
            Assert.NotEmpty(first.Rows.Cast<DataRow>());
            Assert.Equal(first.Columns.Count, metadata.Rows.Count);
            first.Rows[0][0] = -1;
            Assert.NotEqual(-1, second.Rows[0][0]);
        }
        Assert.Throws<ArgumentException>(() => DemoData.CreateTable("NOT_A_TABLE"));
    }

    [Fact]
    public void DemoBrowserIsOfflineReadOnlyAndSupportsLocalBrowsing()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                using DatabaseBrowserForm browser = DatabaseBrowserForm.CreateDemo(() => { }, () => { });
                ListBox tables = Field<ListBox>(browser, "lstTables");
                DataGridView grid = Field<DataGridView>(browser, "gridRows");
                TextBox filter = Field<TextBox>(browser, "txtRowFilter");
                TabControl tabs = Field<TabControl>(browser, "tabTableView");
                Assert.False(Field<System.Windows.Forms.Timer>(browser, "reconnectTimer").Enabled);
                Assert.Equal(DemoData.TableNames.Count, tables.Items.Count);
                Assert.True(grid.ReadOnly);
                Assert.False(Field<Button>(browser, "btnCommit").Enabled);
                Assert.False(Field<Button>(browser, "btnApplyWhere").Enabled);
                Assert.False(Field<TextBox>(browser, "txtWhereFilter").Enabled);
                Assert.Contains("OFFLINE DEMO", browser.Text);
                ToolStripMenuItem diagnostics = browser.MainMenuStrip!.Items
                    .OfType<ToolStripMenuItem>().Single(item => item.Text == "Diagnostics");
                Assert.True(diagnostics.DropDownItems.OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "SQL Worksheet...").Enabled);
                ToolStripMenuItem invalidObjects = diagnostics.DropDownItems.OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "Invalid Objects");
                Assert.False(invalidObjects.DropDownItems.OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "Recompile invalid objects...").Enabled);
                Assert.True(browser.MainMenuStrip.Items.OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "Objects").Enabled);
                PropertyInfo connection = typeof(DatabaseBrowserForm).GetProperty(
                    "connectionString", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Assert.IsType<InvalidOperationException>(
                    Assert.Throws<TargetInvocationException>(() => connection.GetValue(browser)).InnerException);

                DataTable customers = Assert.IsType<DataTable>(grid.DataSource);
                filter.Text = "Avery";
                Assert.Single(customers.DefaultView.Cast<DataRowView>());
                tables.SelectedIndex = 1;
                DataTable orders = Assert.IsType<DataTable>(grid.DataSource);
                Assert.Equal("ORDERS", orders.TableName);
                Assert.True(grid.ReadOnly);
                MethodInfo sort = typeof(DatabaseBrowserForm).GetMethod(
                    "GridRows_ColumnHeaderMouseClick", BindingFlags.Instance | BindingFlags.NonPublic)!;
                DataGridViewCellMouseEventArgs click = new DataGridViewCellMouseEventArgs(
                    0, -1, 0, 0, new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0));
                sort.Invoke(browser, new object?[] { grid, click });
                sort.Invoke(browser, new object?[] { grid, click });
                Assert.Equal(5020, orders.DefaultView[0]["ORDER_ID"]);
                typeof(DatabaseBrowserForm).GetMethod(
                    "BtnRefreshTable_Click", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(browser, new object?[] { null, EventArgs.Empty });
                Assert.Equal(5020, Assert.IsType<DataTable>(grid.DataSource).DefaultView[0]["ORDER_ID"]);
                browser.CreateControl();
                _ = tabs.Handle;
                tabs.SelectedTab = Field<TabPage>(browser, "tabColumns");
                Assert.NotNull(Field<DataGridView>(browser, "gridColumns").DataSource);
                foreach ((string tab, string gridName) in new[]
                {
                    ("tabConstraints", "gridConstraints"), ("tabTriggers", "gridTriggers"),
                    ("tabIndexes", "gridIndexes"), ("tabDetails", "gridTableDetails")
                })
                {
                    tabs.SelectedTab = Field<TabPage>(browser, tab);
                    Assert.NotNull(Field<DataGridView>(browser, gridName).DataSource);
                }

                using SqlWorksheetForm worksheet = SqlWorksheetForm.CreateDemo();
                Assert.Contains("OFFLINE DEMO", worksheet.Text);
                Assert.True(Field<SqlEditor>(worksheet, "sqlEditor").ReadOnly);
                Assert.False(Field<Button>(worksheet, "runButton").Enabled);
                Assert.False(Field<Button>(worksheet, "historyButton").Enabled);
                Assert.NotNull(Field<DataGridView>(worksheet, "resultsGrid").DataSource);
                typeof(SqlWorksheetForm).GetMethod(
                    "RunButton_Click", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(worksheet, new object?[] { null, EventArgs.Empty });
                Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(
                    () => typeof(SqlWorksheetForm).GetProperty("executor",
                        BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(worksheet)).InnerException);

                using DatabaseObjectsForm objects = DatabaseObjectsForm.CreateDemo(null);
                Assert.Contains("OFFLINE DEMO", objects.Text);
                Task load = (Task)typeof(DatabaseObjectsForm).GetMethod(
                    "LoadObjectsAsync", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(objects, null)!;
                load.GetAwaiter().GetResult();
                Assert.NotNull(Field<DataGridView>(objects, "objectsGrid").DataSource);
                Assert.IsType<InvalidOperationException>(Assert.Throws<TargetInvocationException>(
                    () => typeof(DatabaseObjectsForm).GetProperty("connectionString",
                        BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(objects)).InnerException);
            }

            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public void DemoMetadataAndDiagnosticsContainOnlyExamples()
    {
        using DataTable orders = DemoData.CreateTable("ORDERS");
        using DataTable constraints = DemoData.CreateMetadata(orders, "Constraints");
        Assert.Contains(constraints.Rows.Cast<DataRow>(),
            row => Equals(row["REFERENCED_TABLE"], "CUSTOMERS"));
        foreach (string title in new[] { "Invalid Objects", "Blocking Sessions", "Current User Sessions" })
        {
            using DataTable result = DemoData.CreateDiagnostic(title);
            Assert.NotEmpty(result.Rows.Cast<DataRow>());
        }
        Assert.Throws<ArgumentException>(() => DemoData.CreateDiagnostic("not a diagnostic"));
        using DataTable objects = DemoData.CreateObjects();
        foreach (DataRow row in objects.Rows)
            Assert.NotEmpty(DemoData.GetObjectDefinition((string)row["OBJECT_NAME"]));
    }

    private static T Field<T>(object instance, string name) =>
        (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(instance)!;
}

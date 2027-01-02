using System.Data;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;

namespace Oraclover.Tests;

public class OfflineDemoTests
{
    [Fact]
    public void OfflineDemoEntryIsLimitedToDebugBuilds()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                using LoginForm login = new LoginForm();
#if DEBUG
                Assert.Contains(login.Controls.OfType<Button>(), button => button.Text == "Offline demo");
#else
                Assert.DoesNotContain(login.Controls.OfType<Button>(), button => button.Text == "Offline demo");
#endif
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Theory]
    [InlineData("1", "107", "4281", true)]
    [InlineData("0", "107", "4281", false)]
    [InlineData("1", "-1", "4281", false)]
    [InlineData("1", "107", "4281' IMMEDIATE", false)]
    [InlineData(null, "107", "4281", false)]
    public void OracleSessionIdentityRejectsInvalidValues(
        string? instance, string sid, string serial, bool valid)
    {
        Assert.Equal(valid, OracleSessionIdentity.TryCreate(instance, sid, serial, out var session));
        if (valid)
            Assert.Equal("ALTER SYSTEM KILL SESSION '107,4281,@1' IMMEDIATE", session.KillCommand);
    }

    [Fact]
    public void DemoBlockingSessionsShowSqlButCannotKillSessions()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                using DatabaseBrowserForm browser = DatabaseBrowserForm.CreateDemo(() => { }, () => { });
                browser.Show();
                ToolStripMenuItem diagnostics = browser.MainMenuStrip!.Items.OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "Diagnostics");
                diagnostics.DropDownItems.OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "Blocking Sessions").PerformClick();
                Form window = Assert.Single(browser.OwnedForms, form => form.Text.StartsWith("Blocking Sessions"));
                Application.DoEvents();
                DataGridView grid = Assert.Single(window.Controls.OfType<DataGridView>());
                Assert.NotNull(grid.DataSource);
                Assert.False(Assert.IsType<DataGridViewTextBoxColumn>(grid.Columns["BLOCKING_SQL"]).Visible);
                FlowLayoutPanel commands = Assert.Single(window.Controls.OfType<FlowLayoutPanel>());
                Assert.True(grid.Top >= commands.Bottom);
                Assert.False(commands.Controls.OfType<Button>()
                    .Single(button => button.Text == "Kill blocking session...").Enabled);
                Panel details = Assert.Single(window.Controls.OfType<Panel>(),
                    panel => panel.Controls.OfType<TextBox>().Any());
                Assert.True(grid.Bottom <= details.Top);
                TextBox sql = Assert.Single(details.Controls.OfType<TextBox>());
                Assert.Contains("UPDATE orders", sql.Text);
                Assert.Contains("not necessarily", sql.Text);
                window.Close();
                browser.Close();
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public void DemoCurrentUserSessionsAllowMultipleSelectionButCannotKill()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                using DatabaseBrowserForm browser = DatabaseBrowserForm.CreateDemo(() => { }, () => { });
                browser.Show();
                ToolStripMenuItem diagnostics = browser.MainMenuStrip!.Items.OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "Diagnostics");
                diagnostics.DropDownItems.OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "Current User Sessions").PerformClick();
                Form window = Assert.Single(browser.OwnedForms, form => form.Text.StartsWith("Current User Sessions"));
                Application.DoEvents();
                DataGridView grid = Assert.Single(window.Controls.OfType<DataGridView>());
                Assert.True(grid.MultiSelect);
                grid.ClearSelection();
                grid.Rows[0].Selected = true;
                grid.Rows[1].Selected = true;
                Assert.True(DatabaseBrowserForm.TryGetSelectedUserSessions(grid, out var selected));
                Assert.Equal(2, selected.Count);
                Assert.Contains(new OracleSessionIdentity(1, 107, 4281), selected);
                Assert.Contains(new OracleSessionIdentity(1, 124, 1357), selected);
                FlowLayoutPanel commands = Assert.Single(window.Controls.OfType<FlowLayoutPanel>());
                Assert.True(grid.Top >= commands.Bottom);
                window.ClientSize = new System.Drawing.Size(850, 450);
                Application.DoEvents();
                Assert.True(grid.Top >= commands.Bottom);
                Assert.False(commands.Controls.OfType<Button>()
                    .Single(button => button.Text == "Kill selected sessions...").Enabled);
                DataTable data = Assert.IsType<DataTable>(grid.DataSource);
                data.Rows[1]["SERIAL#"] = DBNull.Value;
                Assert.False(DatabaseBrowserForm.TryGetSelectedUserSessions(grid, out _));
                grid.ClearSelection();
                Assert.False(DatabaseBrowserForm.TryGetSelectedUserSessions(grid, out _));
                window.Close();
                browser.Close();
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public void MainWindowMenuCanOpenBeforeItsWindowListIsPopulated()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                using MainForm main = new MainForm();
                ToolStripMenuItem windowMenu = main.MainMenuStrip!.Items
                    .OfType<ToolStripMenuItem>().Single(item => item.Text == "Window");
                Assert.True(windowMenu.HasDropDownItems);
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
    public void MainWindowTitleTracksConnectionWithoutShowingPassword()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                using MainForm main = new MainForm();
                Type type = typeof(MainForm);
                FieldInfo connection = type.GetField("connectionString", BindingFlags.Instance | BindingFlags.NonPublic)!;
                FieldInfo identity = type.GetField("connectionIdentity", BindingFlags.Instance | BindingFlags.NonPublic)!;
                FieldInfo demo = type.GetField("isDemoMode", BindingFlags.Instance | BindingFlags.NonPublic)!;
                MethodInfo update = type.GetMethod("UpdateConnectionStatus", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Assert.Equal("Oraclover - Main Window", main.Text);
                connection.SetValue(main, "Password=secret");
                identity.SetValue(main, "USER @ host:1521/service");
                update.Invoke(main, null);
                Assert.Equal("Oraclover - Main Window - USER @ host:1521/service", main.Text);
                Assert.DoesNotContain("secret", main.Text);
                connection.SetValue(main, null);
                identity.SetValue(main, "OFFLINE DEMO - fictional data");
                demo.SetValue(main, true);
                update.Invoke(main, null);
                Assert.Equal("Oraclover - Main Window - OFFLINE DEMO - fictional data", main.Text);
                demo.SetValue(main, false);
                identity.SetValue(main, null);
                update.Invoke(main, null);
                Assert.Equal("Oraclover - Main Window", main.Text);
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
    public void InvalidObjectsDemoRefreshesWithoutEnablingRecompilation()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                using DatabaseBrowserForm browser = DatabaseBrowserForm.CreateDemo(() => { }, () => { });
                browser.Show();
                ToolStripMenuItem diagnostics = browser.MainMenuStrip!.Items.OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "Diagnostics");
                ToolStripMenuItem invalidObjects = diagnostics.DropDownItems.OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "Invalid Objects");
                Assert.True(invalidObjects.Enabled);
                Assert.Empty(invalidObjects.DropDownItems);
                invalidObjects.PerformClick();
                InvalidObjectsForm form = Assert.IsType<InvalidObjectsForm>(
                    Assert.Single(browser.OwnedForms, window => window is InvalidObjectsForm));
                DataGridView grid = Field<DataGridView>(form, "resultsGrid");
                Button refresh = Field<Button>(form, "refreshButton");
                Stopwatch timer = Stopwatch.StartNew();
                while ((grid.DataSource == null || !refresh.Enabled) &&
                    timer.Elapsed < TimeSpan.FromSeconds(5))
                {
                    Application.DoEvents();
                    Thread.Sleep(10);
                }
                DataTable first = Assert.IsType<DataTable>(grid.DataSource);
                Assert.True(refresh.Enabled, "The initial refresh did not finish.");
                Assert.Single(first.Rows.Cast<DataRow>());
                Assert.False(Field<Button>(form, "recompileButton").Enabled);
                Assert.False(Field<Button>(form, "recompileAllButton").Enabled);
                refresh.PerformClick();
                timer.Restart();
                while ((ReferenceEquals(first, grid.DataSource) || !refresh.Enabled) &&
                    timer.Elapsed < TimeSpan.FromSeconds(5))
                {
                    Application.DoEvents();
                    Thread.Sleep(10);
                }
                Assert.NotSame(first, grid.DataSource);
                Assert.True(refresh.Enabled, "The requested refresh did not finish.");
                Assert.Single(Assert.IsType<DataTable>(grid.DataSource).Rows.Cast<DataRow>());
                form.Close();
                browser.Close();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)),
            "The Invalid Objects refresh test did not finish; a dialog may be blocking it.");
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public void ConnectionIdentityIsShownWithoutPasswordInWindowTitlesOrLabels()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                const string identity = "USER @ host:1521/service";
                using SqlWorksheetForm worksheet = new SqlWorksheetForm("Password=secret", identity);
                using DatabaseObjectsForm objects = new DatabaseObjectsForm("Password=secret", null, identity);
                using InvalidObjectsForm invalid = new InvalidObjectsForm("Password=secret", identity, null);
                foreach (Form form in new Form[] { worksheet, objects, invalid })
                {
                    Assert.DoesNotContain("secret", form.Text);
                    Label label = Assert.Single(form.Controls.OfType<Label>(),
                        item => item.Text.StartsWith("Connection: ", StringComparison.Ordinal));
                    Assert.Equal($"Connection: {identity}", label.Text);
                    Assert.DoesNotContain("secret", label.Text);
                }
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
    public void BrowserViewShortcutsFocusSearchesAndRefreshThroughExistingAction()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                using DatabaseBrowserForm browser = DatabaseBrowserForm.CreateDemo(() => { }, () => { });
                browser.Show();
                Application.DoEvents();
                TextBox tableSearch = Field<TextBox>(browser, "txtSearch");
                TextBox rowFilter = Field<TextBox>(browser, "txtRowFilter");
                Button refreshButton = Field<Button>(browser, "btnRefreshTable");
                DataGridView grid = Field<DataGridView>(browser, "gridRows");
                ToolStripMenuItem view = browser.MainMenuStrip!.Items.OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "View");
                ToolStripMenuItem filterRows = view.DropDownItems.OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "Filter loaded rows");
                ToolStripMenuItem refresh = view.DropDownItems.OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "Refresh current table");
                MethodInfo processKey = typeof(DatabaseBrowserForm).GetMethod(
                    "ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!;
                bool PressShortcut(Keys keys)
                {
                    Message message = Message.Create(browser.Handle, 0x100, IntPtr.Zero, IntPtr.Zero);
                    return (bool)processKey.Invoke(browser, new object[] { message, keys })!;
                }

                tableSearch.Text = "CUST";
                Assert.True(PressShortcut(Keys.Control | Keys.Shift | Keys.F));
                Assert.True(tableSearch.Focused);
                Assert.Equal(tableSearch.Text.Length, tableSearch.SelectionLength);

                rowFilter.Text = "Avery";
                Assert.True(PressShortcut(Keys.Control | Keys.F));
                Assert.True(rowFilter.Focused);
                Assert.Equal(rowFilter.Text.Length, rowFilter.SelectionLength);
                BindingSource rows = Assert.IsType<BindingSource>(grid.DataSource);
                DataTable beforeRefresh = Assert.IsType<DataTable>(rows.DataSource);
                Assert.True(PressShortcut(Keys.F5));
                DataTable afterRefresh = Assert.IsType<DataTable>(rows.DataSource);
                Assert.NotSame(beforeRefresh, afterRefresh);
                Assert.Equal("Avery", rowFilter.Text);
                Assert.Single(afterRefresh.DefaultView.Cast<DataRowView>());

                Field<FlowLayoutPanel>(browser, "tableToolbar").Enabled = false;
                Assert.False(refreshButton.Enabled);
                Assert.False(refresh.Enabled);
                Assert.False(filterRows.Enabled);
                Field<FlowLayoutPanel>(browser, "tableToolbar").Enabled = true;
                Assert.True(refresh.Enabled);
                Assert.True(filterRows.Enabled);
                browser.Close();
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "Browser shortcut test timed out.");
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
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
                Assert.Equal("Table Browser - CUSTOMERS", browser.Text);
                Assert.Contains("OFFLINE DEMO", Field<Label>(browser, "lblTableSummary").Text);
                ToolStripMenuItem diagnostics = browser.MainMenuStrip!.Items
                    .OfType<ToolStripMenuItem>().Single(item => item.Text == "Diagnostics");
                Assert.True(diagnostics.DropDownItems.OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "SQL Worksheet...").Enabled);
                ToolStripMenuItem invalidObjects = diagnostics.DropDownItems.OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "Invalid Objects");
                Assert.True(invalidObjects.Enabled);
                Assert.Empty(invalidObjects.DropDownItems);
                Assert.True(browser.MainMenuStrip.Items.OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "Objects").Enabled);
                PropertyInfo connection = typeof(DatabaseBrowserForm).GetProperty(
                    "connectionString", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Assert.IsType<InvalidOperationException>(
                    Assert.Throws<TargetInvocationException>(() => connection.GetValue(browser)).InnerException);

                DataTable customers = Assert.IsType<DataTable>(
                    Assert.IsType<BindingSource>(grid.DataSource).DataSource);
                filter.Text = "Avery";
                Assert.Single(customers.DefaultView.Cast<DataRowView>());
                tables.SelectedIndex = 1;
                Assert.Equal("Table Browser - ORDERS", browser.Text);
                DataTable orders = Assert.IsType<DataTable>(
                    Assert.IsType<BindingSource>(grid.DataSource).DataSource);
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
                Assert.Equal(5020, Assert.IsType<DataTable>(
                    Assert.IsType<BindingSource>(grid.DataSource).DataSource).DefaultView[0]["ORDER_ID"]);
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
    public void WorksheetIsIndependentButClosesWithItsBrowser()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                using DatabaseBrowserForm browser = DatabaseBrowserForm.CreateDemo(() => { }, () => { });
                browser.Show();
                ToolStripMenuItem diagnostics = browser.MainMenuStrip!.Items
                    .OfType<ToolStripMenuItem>().Single(item => item.Text == "Diagnostics");
                diagnostics.DropDownItems.OfType<ToolStripMenuItem>()
                    .Single(item => item.Text == "SQL Worksheet...").PerformClick();
                SqlWorksheetForm worksheet = Assert.Single(Field<List<SqlWorksheetForm>>(browser, "openWorksheets"));
                Assert.Null(worksheet.Owner);
                browser.Close();
                Assert.True(worksheet.IsDisposed);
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

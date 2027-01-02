using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;

namespace Oraclover.Tests;

public class BrowserPageBindingTests
{
    [Fact]
    public void AppendingPageBatchesNotificationsAndPreservesCurrentRowAndEdits()
    {
        RunOnSta(() =>
        {
            using DatabaseBrowserForm browser = DatabaseBrowserForm.CreateDemo(() => { }, () => { });
            DataGridView grid = Field<DataGridView>(browser, "gridRows");
            TextBox filter = Field<TextBox>(browser, "txtRowFilter");
            BindingSource binding = Field<BindingSource>(browser, "tableRowsBinding");
            DataTable table = Field<DataTable>(browser, "currentTable");
            browser.CreateControl();
            grid.CreateControl();
            filter.Text = "Portland";
            grid.CurrentCell = grid.Rows[1].Cells["CUSTOMER_NAME"];
            DataRow selected = Assert.IsType<DataRowView>(grid.CurrentRow?.DataBoundItem).Row;
            selected["CUSTOMER_NAME"] = "Edited name";
            using DataTable page = table.Clone();
            page.Rows.Add(5001, "New customer", "new@example.com", "Portland", "ACTIVE",
                new DateTime(2025, 1, 1)).AcceptChanges();
            page.Rows.Add(5002, "Other customer", "other@example.com", "Austin", "ACTIVE",
                new DateTime(2025, 1, 1)).AcceptChanges();
            List<ListChangedType> notifications = new List<ListChangedType>();
            binding.ListChanged += (_, e) => notifications.Add(e.ListChangedType);

            Append(browser, table, page);

            Assert.Equal(new[] { ListChangedType.Reset }, notifications);
            Assert.Same(selected, Assert.IsType<DataRowView>(grid.CurrentRow?.DataBoundItem).Row);
            Assert.NotNull(grid.CurrentCell?.OwningColumn);
            Assert.Equal("CUSTOMER_NAME", grid.CurrentCell.OwningColumn.DataPropertyName);
            Assert.Equal(DataRowState.Modified, selected.RowState);
            Assert.Equal("Edited name", selected["CUSTOMER_NAME"]);
            Assert.Equal(3, table.DefaultView.Count);
            Assert.Equal(DataRowState.Unchanged, table.Rows[^1].RowState);
            Assert.Equal(DataRowState.Unchanged, table.Rows[^2].RowState);
            DataGridViewCellFormattingEventArgs formatting = new DataGridViewCellFormattingEventArgs(
                grid.CurrentCell.ColumnIndex, grid.CurrentCell.RowIndex, "Edited name",
                typeof(string), new DataGridViewCellStyle { BackColor = Color.Empty });
            typeof(DatabaseBrowserForm).GetMethod(
                "GridRows_CellFormatting", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(browser, new object?[] { grid, formatting });
            Assert.Equal(Field<Color>(browser, "stagedCellBackColor"), formatting.CellStyle!.BackColor);
        });
    }

    [Fact]
    public void AppendingWhileCurrentRowHasProposedEditDoesNotCommitOrDiscardIt()
    {
        RunOnSta(() =>
        {
            using DatabaseBrowserForm browser = DatabaseBrowserForm.CreateDemo(() => { }, () => { });
            DataGridView grid = Field<DataGridView>(browser, "gridRows");
            DataTable table = Field<DataTable>(browser, "currentTable");
            browser.CreateControl();
            grid.CreateControl();
            grid.CurrentCell = grid.Rows[0].Cells["CUSTOMER_NAME"];
            DataRow selected = Assert.IsType<DataRowView>(grid.CurrentRow?.DataBoundItem).Row;
            selected.BeginEdit();
            selected["CUSTOMER_NAME"] = "Proposed name";
            using DataTable page = table.Clone();
            page.Rows.Add(5001, "New customer", "new@example.com", "Portland", "ACTIVE",
                new DateTime(2025, 1, 1)).AcceptChanges();

            Append(browser, table, page);

            Assert.True(selected.HasVersion(DataRowVersion.Proposed));
            Assert.Equal("Proposed name", selected["CUSTOMER_NAME", DataRowVersion.Proposed]);
            Assert.Equal(DataRowState.Unchanged, selected.RowState);
            Assert.Same(selected, Assert.IsType<DataRowView>(grid.CurrentRow?.DataBoundItem).Row);
            selected.CancelEdit();
        });
    }

    [Fact]
    public void AppendingPagePreservesScrollPosition()
    {
        RunOnSta(() =>
        {
            using DatabaseBrowserForm browser = DatabaseBrowserForm.CreateDemo(() => { }, () => { });
            DataGridView grid = Field<DataGridView>(browser, "gridRows");
            DataTable table = Field<DataTable>(browser, "currentTable");
            browser.CreateControl();
            grid.CreateControl();
            for (int i = 0; i < 80; i++)
                table.Rows.Add(5000 + i, $"Person {i}", "test@example.com", "Austin", "ACTIVE",
                    new DateTime(2025, 1, 1)).AcceptChanges();
            grid.CurrentCell = grid.Rows[55].Cells["CUSTOMER_NAME"];
            grid.FirstDisplayedScrollingRowIndex = 50;
            DataRow selected = Assert.IsType<DataRowView>(grid.CurrentRow?.DataBoundItem).Row;
            DataRow first = Assert.IsType<DataRowView>(
                grid.Rows[grid.FirstDisplayedScrollingRowIndex].DataBoundItem).Row;
            using DataTable page = table.Clone();
            page.Rows.Add(9000, "New customer", "new@example.com", "Portland", "ACTIVE",
                new DateTime(2025, 1, 1)).AcceptChanges();

            Append(browser, table, page);

            Assert.Same(selected, Assert.IsType<DataRowView>(grid.CurrentRow?.DataBoundItem).Row);
            Assert.Same(first, Assert.IsType<DataRowView>(
                grid.Rows[grid.FirstDisplayedScrollingRowIndex].DataBoundItem).Row);
        });
    }

    [Fact]
    public void FailedAppendRestoresNotificationsAndExistingSelection()
    {
        RunOnSta(() =>
        {
            using DatabaseBrowserForm browser = DatabaseBrowserForm.CreateDemo(() => { }, () => { });
            DataGridView grid = Field<DataGridView>(browser, "gridRows");
            BindingSource binding = Field<BindingSource>(browser, "tableRowsBinding");
            DataTable table = Field<DataTable>(browser, "currentTable");
            browser.CreateControl();
            grid.CreateControl();
            table.PrimaryKey = new[] { table.Columns["CUSTOMER_ID"]! };
            grid.CurrentCell = grid.Rows[1].Cells["CUSTOMER_NAME"];
            DataRow selected = Assert.IsType<DataRowView>(grid.CurrentRow?.DataBoundItem).Row;
            int rowCount = table.Rows.Count;
            using DataTable page = table.Clone();
            page.Constraints.Clear();
            page.Rows.Add(5001, "New customer", "new@example.com", "Portland", "ACTIVE",
                new DateTime(2025, 1, 1)).AcceptChanges();
            page.ImportRow(table.Rows[0]);

            Assert.Throws<ConstraintException>(() => Append(browser, table, page));

            Assert.Equal(rowCount, table.Rows.Count);
            Assert.True(binding.RaiseListChangedEvents);
            Assert.Same(selected, Assert.IsType<DataRowView>(grid.CurrentRow?.DataBoundItem).Row);
        });
    }

    private static void Append(DatabaseBrowserForm browser, DataTable table, DataTable page)
    {
        try
        {
            typeof(DatabaseBrowserForm).GetMethod(
                "AppendTablePage", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(browser, new object[] { table, page });
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    private static T Field<T>(DatabaseBrowserForm browser, string name) =>
        (T)typeof(DatabaseBrowserForm).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(browser)!;

    private static void RunOnSta(Action action)
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}

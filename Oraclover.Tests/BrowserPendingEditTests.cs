using System.Data;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;

namespace Oraclover.Tests;

public class BrowserPendingEditTests
{
    [Fact]
    public void RestagingBlobKeepsTheViewingWindowOriginal()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                using DatabaseBrowserForm browser = new DatabaseBrowserForm(
                    "InvalidKey=value", false, "test", () => { }, () => { });
                using DataTable table = new DataTable();
                table.Columns.Add("ID", typeof(int));
                DataRow row = table.Rows.Add(1);
                RowLocator locator = new RowLocator(new List<string>(), new());
                byte[] original = { 1, 2 };
                MethodInfo stage = typeof(DatabaseBrowserForm).GetMethod(
                    "StageBlobEdit", BindingFlags.Instance | BindingFlags.NonPublic)!;
                MethodInfo find = typeof(DatabaseBrowserForm).GetMethod(
                    "FindPendingBlobEdit", BindingFlags.Instance | BindingFlags.NonPublic)!;

                stage.Invoke(browser, new object?[] { row, "PAYLOAD", locator, new byte[] { 3 }, original });
                stage.Invoke(browser, new object?[] { row, "PAYLOAD", locator, new byte[] { 4 }, original });
                object pending = find.Invoke(browser, new object[] { row, "PAYLOAD" })!;

                Assert.Same(original, pending.GetType().GetProperty("OriginalBytes")!.GetValue(pending));
                Assert.Equal(new byte[] { 4 },
                    Assert.IsType<byte[]>(pending.GetType().GetProperty("Bytes")!.GetValue(pending)));
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public void InvalidUncommittedCellCountsAsStagedChange()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                using DatabaseBrowserForm browser = new DatabaseBrowserForm(
                    "InvalidKey=value", false, "test", () => { }, () => { });
                FieldInfo field = typeof(DatabaseBrowserForm).GetField(
                    "gridRows", BindingFlags.Instance | BindingFlags.NonPublic)!;
                DataGridView grid = (DataGridView)field.GetValue(browser)!;
                grid.ReadOnly = false;
                grid.Columns.Add(new DataGridViewTextBoxColumn
                {
                    Name = "TEST_VALUE",
                    ValueType = typeof(int)
                });
                grid.Rows.Add(1);
                grid.DataError += (_, e) => e.ThrowException = false;
                browser.CreateControl();
                grid.CreateControl();
                grid.CurrentCell = grid.Rows[0].Cells[0];

                Assert.True(grid.BeginEdit(true));
                TextBox editor = Assert.IsAssignableFrom<TextBox>(grid.EditingControl);
                editor.Text = "not a number";

                Assert.True(browser.HasStagedChanges());
                grid.CancelEdit();
                Assert.False(browser.HasStagedChanges());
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
}

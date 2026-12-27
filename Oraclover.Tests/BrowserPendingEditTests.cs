using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;

namespace Oraclover.Tests;

public class BrowserPendingEditTests
{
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

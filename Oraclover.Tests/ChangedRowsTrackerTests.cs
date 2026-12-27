using System.Data;

namespace Oraclover.Tests;

public class ChangedRowsTrackerTests
{
    [Fact]
    public void TracksEditsAcrossMultipleRowsUntilAllAreReverted()
    {
        using DataTable table = new DataTable();
        table.Columns.Add("Name", typeof(string));
        DataRow first = table.Rows.Add("first");
        DataRow second = table.Rows.Add("second");
        table.AcceptChanges();
        int notifications = 0;
        using ChangedRowsTracker tracker = new ChangedRowsTracker(table, () => notifications++);

        first["Name"] = "changed";
        second.Delete();
        Assert.True(tracker.HasChanges);
        Assert.Equal(1, notifications);

        first.RejectChanges();
        Assert.True(tracker.HasChanges);
        second.RejectChanges();

        Assert.False(tracker.HasChanges);
        Assert.Equal(2, notifications);
    }

    [Fact]
    public void TracksAddedRowsAndClearsAfterAcceptingOrRemovingThem()
    {
        using DataTable table = new DataTable();
        table.Columns.Add("Name", typeof(string));
        using ChangedRowsTracker tracker = new ChangedRowsTracker(table, () => { });

        DataRow added = table.Rows.Add("new");
        Assert.True(tracker.HasChanges);
        added.AcceptChanges();
        Assert.False(tracker.HasChanges);

        added = table.Rows.Add("discarded");
        Assert.True(tracker.HasChanges);
        table.Rows.Remove(added);
        Assert.False(tracker.HasChanges);
    }

    [Fact]
    public void ClearAndDisposeDetachTracking()
    {
        using DataTable table = new DataTable();
        table.Columns.Add("Name", typeof(string));
        int notifications = 0;
        using ChangedRowsTracker tracker = new ChangedRowsTracker(table, () => notifications++);
        table.Rows.Add("pending");
        table.Clear();
        Assert.False(tracker.HasChanges);
        Assert.Equal(2, notifications);

        tracker.Dispose();
        table.Rows.Add("after dispose");
        Assert.False(tracker.HasChanges);
        Assert.Equal(2, notifications);
    }
}

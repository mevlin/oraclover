using System;
using System.Collections.Generic;
using System.Data;

namespace Oraclover;

internal sealed class ChangedRowsTracker : IDisposable
{
    private readonly DataTable table;
    private readonly Action changesChanged;
    private readonly HashSet<DataRow> changedRows = new HashSet<DataRow>();

    public ChangedRowsTracker(DataTable table, Action changesChanged)
    {
        this.table = table;
        this.changesChanged = changesChanged;
        table.RowChanged += OnRowChanged;
        table.RowDeleted += OnRowChanged;
        table.TableCleared += OnTableCleared;
    }

    public bool HasChanges => changedRows.Count != 0;

    private void OnRowChanged(object? sender, DataRowChangeEventArgs e)
    {
        bool hadChanges = HasChanges;
        if (e.Row.RowState is DataRowState.Unchanged or DataRowState.Detached)
        {
            changedRows.Remove(e.Row);
        }
        else
        {
            changedRows.Add(e.Row);
        }
        if (hadChanges != HasChanges) changesChanged();
    }

    private void OnTableCleared(object? sender, DataTableClearEventArgs e)
    {
        bool hadChanges = HasChanges;
        changedRows.Clear();
        if (hadChanges) changesChanged();
    }

    public void Dispose()
    {
        table.RowChanged -= OnRowChanged;
        table.RowDeleted -= OnRowChanged;
        table.TableCleared -= OnTableCleared;
        changedRows.Clear();
    }
}

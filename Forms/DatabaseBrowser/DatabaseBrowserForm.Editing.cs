using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Forms;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover
{
    public partial class DatabaseBrowserForm
    {
        private async void BtnCommit_Click(object? sender, EventArgs e)
        {
            if (committingTableChanges || tableLoadCancellation != null) return;
            if (!gridRows.EndEdit())
            {
                MessageBox.Show("The current cell value is invalid. Correct it or roll back the edits.",
                    "Cannot commit", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (currentTable == null || currentTableName == null ||
                (currentPrimaryKeyColumns.Count == 0 && !editingWithoutPrimaryKey))
            {
                return;
            }

            DataRow[] changedRows = currentTable.Select(
                null, null, DataViewRowState.ModifiedCurrent);
            DataRow[] addedRows = currentTable.Select(
                null, null, DataViewRowState.Added);
            DataRow[] deletedRows = currentTable.Select(
                null, null, DataViewRowState.Deleted);
            if (changedRows.Length == 0 && addedRows.Length == 0 &&
                deletedRows.Length == 0 && pendingBlobEdits.Count == 0)
            {
                return;
            }

            string tableName = currentTableName;
            DataTable table = currentTable;
            List<string> primaryKeys = new List<string>(currentPrimaryKeyColumns);
            string? rowIdColumn = currentRowIdColumnName;
            TableEditService.DeleteTarget[] deletedTargets;
            try
            {
                deletedTargets = Array.ConvertAll(
                    deletedRows, row => TableEditService.CreateDeleteTarget(
                        tableName, BuildRowLocator(tableName, row), row,
                        currentColumnTypes, rowIdColumn));
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex, $"Preparing changes to table: {tableName}");
                MessageBox.Show($"Unable to prepare changes: {ex.Message}", "Commit failed",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            PendingBlobEdit[] blobEdits = pendingBlobEdits.ToArray();
            using System.Windows.Forms.Timer progressTimer = new System.Windows.Forms.Timer();
            Stopwatch elapsed = Stopwatch.StartNew();
            progressTimer.Interval = 250;
            progressTimer.Tick += (_, _) =>
                lblTableInfo.Text = $"Committing... {elapsed.Elapsed:hh\\:mm\\:ss} elapsed (remaining time unknown).";
            committingTableChanges = true;
            Enabled = false;
            UseWaitCursor = true;
            lblTableInfo.Text = "Committing... (remaining time unknown).";
            progressTimer.Start();
            try
            {
                await Task.Run(() =>
                {
                    using OracleConnection connection = new OracleConnection(connectionString);
                    connection.Open();
                    using OracleTransaction transaction = connection.BeginTransaction();
                    bool commitStarted = false;
                    try
                    {
                        foreach (TableEditService.DeleteTarget target in deletedTargets)
                            TableEditService.DeleteRow(connection, transaction, tableName, target);
                        foreach (DataRow row in changedRows)
                            TableEditService.UpdateRow(connection, transaction, tableName, primaryKeys, rowIdColumn, row);
                        foreach (DataRow row in addedRows)
                            TableEditService.InsertRow(connection, transaction, tableName, row, rowIdColumn);
                        foreach (PendingBlobEdit edit in blobEdits)
                            TableEditService.UpdateBlob(
                                connection, transaction, tableName, edit.ColumnName, edit.Locator,
                                edit.Bytes, edit.OriginalBytes);
                        commitStarted = true;
                        transaction.Commit();
                    }
                    catch (Exception ex)
                    {
                        if (commitStarted)
                            throw new InvalidOperationException(
                                "Commit failed; the final database state may be uncertain. Verify it before retrying.", ex);
                        try
                        {
                            transaction.Rollback();
                        }
                        catch (Exception rollbackException)
                        {
                            throw new AggregateException(
                                "The changes failed and rollback also failed; the database state may be uncertain.",
                                ex, rollbackException);
                        }
                        throw;
                    }
                });
                table.AcceptChanges();
                RestorePrimaryKeyCellReadOnlyState();
                pendingBlobEdits.Clear();
                MessageBox.Show("Changes committed.", "Commit complete",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex, $"Committing changes to table: {tableName}");
                MessageBox.Show(
                    $"Unable to complete the commit: {ex.Message}{Environment.NewLine}" +
                    "Verify the database state before retrying.", "Commit failed",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                progressTimer.Stop();
                committingTableChanges = false;
                Enabled = true;
                UseWaitCursor = false;
                UpdateTableInfo();
                UpdateActionButtons();
            }
        }

        private void BtnRollback_Click(object? sender, EventArgs e)
        {
            gridRows.CancelEdit();
            if (currentTable == null) return;

            currentTable.RejectChanges();
            pendingBlobEdits.Clear();
            gridRows.Refresh();
            UpdateActionButtons();
        }

        private void RestorePrimaryKeyCellReadOnlyState()
        {
            foreach (DataGridViewRow gridRow in gridRows.Rows)
            {
                if (gridRow.IsNewRow) continue;

                foreach (string primaryKeyColumn in currentPrimaryKeyColumns)
                {
                    DataGridViewColumn? column = gridRows.Columns[primaryKeyColumn];
                    if (column != null)
                    {
                        gridRow.Cells[column.Index].ReadOnly = true;
                    }
                }
            }
        }

        private void BtnEnableEditing_Click(object? sender, EventArgs e)
        {
            if (currentTable == null ||
                currentPrimaryKeyColumns.Count > 0 ||
                currentRowIdColumnName == null)
            {
                return;
            }

            DialogResult result = MessageBox.Show(
                "This table has no primary key. Edits will target the loaded Oracle ROWID instead. " +
                "If rows are reorganized before committing, the update will fail rather than guess which row to change. " +
                "Enable editing anyway?",
                "Edit table without a primary key",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes) return;

            editingWithoutPrimaryKey = true;
            gridRows.ReadOnly = false;
            btnEnableEditing.Visible = false;
            UpdateTableInfo();
            UpdateActionButtons();
        }

        private void BtnAddRow_Click(object? sender, EventArgs e)
        {
            if (currentTable == null ||
                (currentPrimaryKeyColumns.Count == 0 && !editingWithoutPrimaryKey))
            {
                return;
            }

            if (!gridRows.EndEdit())
            {
                MessageBox.Show(
                    "Correct the invalid cell value before adding a row.",
                    "Cannot add row",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            if (txtRowFilter.Text.Length > 0)
            {
                txtRowFilter.Clear();
            }

            DataRow newRow = currentTable.NewRow();
            currentTable.Rows.Add(newRow);
            DataGridViewRow? gridRow = null;
            foreach (DataGridViewRow candidate in gridRows.Rows)
            {
                if (candidate.DataBoundItem is DataRowView rowView &&
                    ReferenceEquals(rowView.Row, newRow))
                {
                    gridRow = candidate;
                    break;
                }
            }

            if (gridRow != null)
            {
                DataGridViewCell? firstEditableCell = null;
                foreach (DataGridViewCell cell in gridRow.Cells)
                {
                    DataGridViewColumn column = gridRows.Columns[cell.ColumnIndex];
                    if (currentPrimaryKeyColumns.Exists(key =>
                        string.Equals(
                            key,
                            column.DataPropertyName,
                            StringComparison.OrdinalIgnoreCase)))
                    {
                        cell.ReadOnly = false;
                    }

                    if (firstEditableCell == null && !cell.ReadOnly && cell.Visible)
                    {
                        firstEditableCell = cell;
                    }
                }

                if (firstEditableCell != null)
                {
                    gridRows.CurrentCell = firstEditableCell;
                    gridRows.BeginEdit(true);
                }
            }

            UpdateActionButtons();
        }

        private void BtnDeleteRow_Click(object? sender, EventArgs e)
        {
            if (currentTable == null || currentTableName == null ||
                (currentPrimaryKeyColumns.Count == 0 && !editingWithoutPrimaryKey) ||
                gridRows.CurrentRow?.DataBoundItem is not DataRowView rowView)
            {
                return;
            }

            if (!gridRows.EndEdit())
            {
                MessageBox.Show(
                    "Correct the invalid cell value before deleting a row.",
                    "Cannot delete row",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            if (rowView.Row.RowState != DataRowState.Added)
            {
                try
                {
                    TableEditService.EnsureDeleteSupported(currentTableName, currentColumnTypes);
                }
                catch (InvalidOperationException ex)
                {
                    MessageBox.Show(this, ex.Message, "Cannot delete row",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
            }

            string prompt = rowView.Row.RowState == DataRowState.Added
                ? "Discard this staged new row?"
                : "Stage deletion of the selected database row?";
            if (MessageBox.Show(
                this,
                prompt,
                "Delete row",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }

            if (rowView.Row.RowState == DataRowState.Added)
            {
                currentTable.Rows.Remove(rowView.Row);
            }
            else
            {
                pendingBlobEdits.RemoveAll(edit => ReferenceEquals(edit.Row, rowView.Row));
                rowView.Row.Delete();
            }

            UpdateActionButtons();
        }

    }
}

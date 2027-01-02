using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using Oracle.ManagedDataAccess.Types;

namespace Oraclover
{
    public partial class DatabaseBrowserForm
    {
        private void ApplyColumnStyles(
            IReadOnlyCollection<string> primaryKeyColumns,
            IReadOnlyCollection<string> uniqueKeyColumns)
        {
            HashSet<string> primaryKeys = new HashSet<string>(
                primaryKeyColumns, StringComparer.OrdinalIgnoreCase);
            HashSet<string> uniqueKeys = new HashSet<string>(
                uniqueKeyColumns, StringComparer.OrdinalIgnoreCase);

            foreach (DataGridViewColumn column in gridRows.Columns)
            {
                bool isPrimaryKey = primaryKeys.Contains(column.Name);
                bool isUniqueKey = uniqueKeys.Contains(column.Name);
                DataColumn? dataColumn = currentTable?.Columns[column.DataPropertyName];
                bool isLargeObject = currentLargeObjectColumns.Contains(
                    column.DataPropertyName) ||
                    dataColumn != null && IsLargeObjectType(dataColumn.DataType);
                column.ReadOnly = isPrimaryKey || isLargeObject ||
                    string.Equals(column.Name, currentRowIdColumnName, StringComparison.OrdinalIgnoreCase);

                FontStyle style = FontStyle.Regular;
                if (isPrimaryKey || isUniqueKey) style |= FontStyle.Bold;
                if (style != FontStyle.Regular)
                {
                    column.DefaultCellStyle.Font = new Font(gridRows.Font, style);
                }
            }
        }

        private void SetGridMonospace(bool enabled)
        {
            monospaceGridEnabled = enabled;
            Font font = enabled ? monospaceGridFont! : standardGridFont;
            gridRows.Font = font;
            gridRows.DefaultCellStyle.Font = font;
            ApplyColumnStyles(currentPrimaryKeyColumns, currentUniqueKeyColumns);
            gridRows.Invalidate();
        }

        private void GridRows_CellValueChanged(object? sender, DataGridViewCellEventArgs e)
        {
            UpdateActionButtons();
        }

        private void GridRows_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            long started = Stopwatch.GetTimestamp();
            try
            {
                if (e.CellStyle != null && currentTableChanges?.HasChanges == true &&
                    IsStagedCell(e.RowIndex, e.ColumnIndex))
                {
                    e.CellStyle.BackColor = stagedCellBackColor;
                }

                if (e.Value is byte[] bytes)
                {
                    e.Value = $"Binary data ({bytes.Length:N0} bytes) - right-click to view";
                    e.FormattingApplied = true;
                    return;
                }
                if (e.Value is OracleBlob)
                {
                    e.Value = "BLOB - right-click to view";
                    e.FormattingApplied = true;
                    return;
                }
                if (e.Value is OracleClob)
                {
                    e.Value = "CLOB - right-click to view";
                    e.FormattingApplied = true;
                    return;
                }

                if ((e.Value == null || e.Value == DBNull.Value) && e.CellStyle != null)
                {
                    e.CellStyle.ForeColor = gridNullTextColor;
                }
            }
            finally
            {
                cellFormattingCount++;
                cellFormattingElapsedTicks += Stopwatch.GetTimestamp() - started;
            }
        }

        private bool IsStagedCell(int rowIndex, int columnIndex)
        {
            if (rowIndex < 0 || rowIndex >= gridRows.Rows.Count ||
                columnIndex < 0 || columnIndex >= gridRows.Columns.Count ||
                gridRows.Rows[rowIndex].DataBoundItem is not DataRowView rowView ||
                rowView.Row.RowState != DataRowState.Modified)
            {
                return false;
            }

            string columnName = gridRows.Columns[columnIndex].DataPropertyName;
            DataColumn? column = rowView.Row.Table.Columns[columnName];
            return column != null &&
                !Equals(
                    rowView.Row[column, DataRowVersion.Original],
                    rowView.Row[column, DataRowVersion.Current]);
        }

        private void GridRows_Paint(object? sender, PaintEventArgs e)
        {
            if (!waitingForGridPaint) return;

            UpdateGridPaintTimingState();
            if (gridPaintTimingStarted == 0) return;

            gridPaintElapsedTicks += Stopwatch.GetTimestamp() - gridPaintTimingStarted;
            gridPaintTimingStarted = 0;
            waitingForGridPaint = false;
            TimeSpan elapsed = TimeSpan.FromSeconds(
                gridPaintElapsedTicks / (double)Stopwatch.Frequency);
            RecordLoadTiming(
                "Grid",
                $"Visible time to first paint: {currentTableName}",
                elapsed,
                $"{gridRows.Rows.Count:N0} grid rows");
        }

        private void UpdateGridPaintTimingState()
        {
            if (!waitingForGridPaint) return;

            bool shouldMeasure = !IsDisposed && !Disposing &&
                Visible && WindowState != FormWindowState.Minimized &&
                tabTableView.SelectedTab == tabData &&
                gridRows.Visible && gridRows.Enabled &&
                !gridLoadingPanel.Visible;
            long now = Stopwatch.GetTimestamp();
            if (shouldMeasure && gridPaintTimingStarted == 0)
            {
                gridPaintTimingStarted = now;
            }
            else if (!shouldMeasure && gridPaintTimingStarted != 0)
            {
                gridPaintElapsedTicks += now - gridPaintTimingStarted;
                gridPaintTimingStarted = 0;
            }
        }

        internal bool HasStagedChanges()
        {
            return !gridRows.EndEdit() ||
                HasTableChanges() ||
                pendingBlobEdits.Count > 0;
        }

        private bool ConfirmDiscardStagedChanges(string operation)
        {
            if (!gridRows.EndEdit())
            {
                MessageBox.Show(
                    "Correct or roll back the invalid cell value before continuing.",
                    "Cannot continue",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return false;
            }

            if (!HasTableChanges() &&
                pendingBlobEdits.Count == 0)
            {
                return true;
            }

            return MessageBox.Show(
                this,
                $"{operation} will discard staged changes. Continue?",
                "Discard staged changes",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        private void UpdateActionButtons()
        {
            UpdateTableInfo();
            bool canEdit = currentTable != null &&
                (currentPrimaryKeyColumns.Count > 0 || editingWithoutPrimaryKey) &&
                !gridRows.ReadOnly;
            bool canCommit = canEdit &&
                (HasTableChanges() || pendingBlobEdits.Count > 0);
            btnAddRow.Enabled = canEdit;
            btnDeleteRow.Enabled = canEdit &&
                gridRows.CurrentRow?.DataBoundItem is DataRowView;
            btnCommit.Enabled = canCommit;
            btnRollback.Enabled = canCommit;
        }

        private void QueueActionButtonsUpdate()
        {
            if (actionButtonsUpdateQueued || IsDisposed || Disposing || !IsHandleCreated) return;

            actionButtonsUpdateQueued = true;
            // DataView can notify the grid before the row-change event updates the tracker.
            BeginInvoke((Action)(() =>
            {
                actionButtonsUpdateQueued = false;
                if (!IsDisposed && !Disposing) UpdateActionButtons();
            }));
        }

        private void UpdateTableInfo()
        {
            if (currentTable == null || currentTableName == null)
            {
                lblTableInfo.Text = "Select a table to view its columns and rows.";
                lblTableSummary.Text = isDemoMode ? connectionIdentity : $"Connected as {connectionIdentity}";
                btnRefreshTable.Enabled = false;
                btnExportCsv.Enabled = false;
                btnApplyWhere.Enabled = false;
                btnLoadAllRows.Visible = false;
                btnLoadAllRows.Enabled = false;
                btnLoadMoreRows.Visible = false;
                btnLoadMoreRows.Enabled = false;
                return;
            }

            int columnCount = currentTable.Columns.Count -
                (currentRowIdColumnName == null ? 0 : 1);
            int visibleRows = currentTable.DefaultView.Count;
            int totalRows = currentTable.Rows.Count;
            string rowCount;
            if (hasMoreRows)
            {
                string loadedRows = visibleRows == totalRows
                    ? $"First {totalRows:N0} rows"
                    : $"{visibleRows:N0} visible in first {totalRows:N0} loaded";
                string totalCount = exactTableRowCount.HasValue
                    ? $"{exactTableRowCount.Value:N0} " +
                        (appliedWhereFilter.Length > 0 ? "matching rows" : "total rows")
                    : totalRowCountPending
                        ? $"more than {totalRows:N0} " +
                            (appliedWhereFilter.Length > 0 ? "matching" : "total") +
                            " rows; counting..."
                        : $"more than {totalRows:N0} " +
                            (appliedWhereFilter.Length > 0 ? "matching" : "total") +
                            " rows; exact count unavailable";
                rowCount = $"{loadedRows}; {totalCount}";
            }
            else
            {
                rowCount = visibleRows == totalRows
                    ? $"{totalRows:N0} rows"
                    : $"{visibleRows:N0} of {totalRows:N0} rows";
            }
            string editStatus = isDemoMode
                ? " (read-only demo)"
                : currentPrimaryKeyColumns.Count > 0
                ? ""
                : editingWithoutPrimaryKey
                    ? " (editing by ROWID; no primary key)"
                    : currentRowIdColumnName != null
                        ? " (read-only: no primary key; editing by ROWID is available)"
                        : " (read-only: no primary key or usable ROWID)";
            bool changesPending =
                HasTableChanges() ||
                pendingBlobEdits.Count > 0;
            lblTableInfo.Text =
                $"{currentTableName} — {columnCount} columns, {rowCount}{editStatus}" +
                (changesPending ? " | staged changes not committed" : "");
            lblTableSummary.Text = (isDemoMode ? connectionIdentity : $"Connected as {connectionIdentity}") +
                (changesPending ? " | staged changes not committed" : "");
            btnRefreshTable.Enabled = true;
            btnExportCsv.Enabled = true;
            btnApplyWhere.Enabled = !isDemoMode;
            btnLoadAllRows.Visible = hasMoreRows;
            btnLoadAllRows.Enabled = hasMoreRows && tableLoadCancellation == null;
            btnLoadMoreRows.Visible = hasMoreRows && tablePageCursor != null;
            btnLoadMoreRows.Enabled = hasMoreRows && tablePageCursor != null &&
                tableLoadCancellation == null;
        }

        private void RestoreTableSelection()
        {
            if (currentTableName == null)
            {
                lstTables.ClearSelected();
                return;
            }

            for (int i = 0; i < lstTables.Items.Count; i++)
            {
                if (lstTables.Items[i] is TableListEntry tableEntry &&
                    string.Equals(tableEntry.TableName, currentTableName,
                        StringComparison.OrdinalIgnoreCase))
                {
                    lstTables.SelectedIndex = i;
                    return;
                }
            }
        }

        private bool HasTableChanges() => currentTableChanges?.HasChanges == true;

    }
}

using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Oraclover
{
    public partial class DatabaseBrowserForm
    {
        private void CloseTablePageCursor()
        {
            TablePageCursor? cursor = tablePageCursor;
            tablePageCursor = null;
            cursor?.Dispose();
        }

        private async void BtnLoadMoreRows_Click(object? sender, EventArgs e)
        {
            if (currentTable == null || currentTableName == null || tablePageCursor == null ||
                tableLoadCancellation != null || committingTableChanges) return;
            if (!gridRows.EndEdit())
            {
                MessageBox.Show("Correct the invalid cell value before loading more rows.",
                    "Cannot load rows", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            DataTable table = currentTable;
            string tableName = currentTableName;
            TablePageCursor cursor = tablePageCursor;
            bool closeCursor = false;
            bool tablesWereEnabled = lstTables.Enabled;
            bool searchWasEnabled = txtSearch.Enabled;
            bool sortWasEnabled = cmbTableSort.Enabled;
            bool toolbarWasEnabled = tableToolbar.Enabled;
            bool actionsWereEnabled = actionPanel.Enabled;
            bool gridWasEnabled = gridRows.Enabled;
            using CancellationTokenSource cancellation = new CancellationTokenSource();
            tableLoadCancellation = cancellation;
            btnCancelTableLoad.Enabled = true;
            gridLoadingLabel.Text = "Loading more rows...";
            btnLoadAllRows.Enabled = false;
            btnLoadMoreRows.Enabled = false;
            lstTables.Enabled = false;
            txtSearch.Enabled = false;
            cmbTableSort.Enabled = false;
            tableToolbar.Enabled = false;
            actionPanel.Enabled = false;
            gridRows.Enabled = false;
            gridLoadingPanel.Visible = true;
            gridLoadingPanel.BringToFront();
            UseWaitCursor = true;

            try
            {
                Stopwatch fetchTimer = Stopwatch.StartNew();
                using DataTable page = await Task.Run(
                    () => cursor.ReadPageAsync(cancellation.Token));
                RecordLoadTiming("Table data", $"Fetch next page: {tableName}",
                    fetchTimer.Elapsed, $"{page.Rows.Count:N0} rows");
                cancellation.Token.ThrowIfCancellationRequested();
                if (IsDisposed || Disposing) return;

                MeasureLoad("Grid", $"Append page: {tableName}", () =>
                {
                    AppendTablePage(table, page);
                    return page.Rows.Count;
                }, count => $"{count:N0} rows");

                hasMoreRows = cursor.HasMoreRows;
                if (!hasMoreRows) CloseTablePageCursor();
                UpdateActionButtons();
            }
            catch (Exception ex) when (IsExpectedTableLoadCancellation(ex, cancellation.Token))
            {
                closeCursor = true;
                if (!IsDisposed && !Disposing)
                {
                    MessageBox.Show(this,
                        "Loading was cancelled. Previously loaded rows and staged changes are preserved. " +
                        "Refresh or use Load all rows to fetch additional rows.",
                        "Loading cancelled", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                closeCursor = true;
                AppErrorLog.Write(ex, $"Loading more rows from table: {tableName}");
                if (!IsDisposed && !Disposing)
                {
                    MessageBox.Show(this,
                        $"Unable to load more rows: {ex.Message}{Environment.NewLine}" +
                        "Previously loaded rows and staged changes are preserved. Refresh or use Load all rows to retry.",
                        "Error loading rows", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            finally
            {
                if (tableLoadCancellationCallbacks != null)
                {
                    try { await tableLoadCancellationCallbacks; }
                    catch (Exception ex) { AppErrorLog.Write(ex, $"Cancelling table load: {tableName}"); }
                    tableLoadCancellationCallbacks = null;
                }
                tableLoadCancellation = null;
                if (closeCursor) CloseTablePageCursor();
                if (IsDisposed || Disposing)
                {
                    CloseTablePageCursor();
                }
                else
                {
                    lstTables.Enabled = tablesWereEnabled;
                    txtSearch.Enabled = searchWasEnabled;
                    cmbTableSort.Enabled = sortWasEnabled;
                    tableToolbar.Enabled = toolbarWasEnabled;
                    actionPanel.Enabled = actionsWereEnabled;
                    gridRows.Enabled = gridWasEnabled;
                    gridLoadingPanel.Visible = false;
                    UseWaitCursor = false;
                    UpdateActionButtons();
                }
            }
        }

        private void AppendTablePage(DataTable table, DataTable page)
        {
            DataRowView? currentRow = gridRows.CurrentRow?.DataBoundItem as DataRowView;
            if (currentRow?.Row.HasVersion(DataRowVersion.Proposed) == true)
            {
                TablePageCursor.AppendPage(table, page);
                return;
            }

            int currentColumn = gridRows.CurrentCell?.ColumnIndex ?? -1;
            int firstIndex = gridRows.FirstDisplayedScrollingRowIndex;
            DataRowView? firstRow = firstIndex >= 0
                ? gridRows.Rows[firstIndex].DataBoundItem as DataRowView
                : null;
            int horizontalOffset = gridRows.HorizontalScrollingOffset;
            tableRowsBinding.RaiseListChangedEvents = false;
            try
            {
                TablePageCursor.AppendPage(table, page);
            }
            finally
            {
                tableRowsBinding.RaiseListChangedEvents = true;
                tableRowsBinding.ResetBindings(false);
                int currentIndex = currentRow == null ? -1 : tableRowsBinding.IndexOf(currentRow);
                if (currentIndex >= 0 && currentColumn >= 0 &&
                    gridRows.Columns[currentColumn].Visible)
                {
                    gridRows.CurrentCell = gridRows.Rows[currentIndex].Cells[currentColumn];
                }

                int firstRowIndex = firstRow == null ? -1 : tableRowsBinding.IndexOf(firstRow);
                if (firstRowIndex >= 0)
                    gridRows.FirstDisplayedScrollingRowIndex = firstRowIndex;
                gridRows.HorizontalScrollingOffset = horizontalOffset;
            }
        }

        private async void BtnLoadAllRows_Click(object? sender, EventArgs e)
        {
            if (currentTableName == null || !hasMoreRows) return;

            string tableName = currentTableName;
            if (!ConfirmDiscardStagedChanges("Loading all rows")) return;

            string rowCount = exactTableRowCount.HasValue
                ? $"The database reports {exactTableRowCount.Value:N0} matching rows. "
                : "The table has more rows than the current limit. ";
            DialogResult result = MessageBox.Show(
                this,
                $"{rowCount}Loading every matching row may take a long time, use substantial " +
                    "memory, and make the application slow or unresponsive. Continue?",
                "Load all rows",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes) return;

            await LoadTableAsync(
                tableName,
                preserveFilters: true,
                loadAllRows: true);
        }

        private async void BtnRefreshTable_Click(object? sender, EventArgs e)
        {
            if (currentTableName == null) return;
            if (!gridRows.EndEdit())
            {
                MessageBox.Show("Correct or roll back the invalid cell value before refreshing.",
                    "Cannot refresh", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (HasStagedChanges())
            {
                DialogResult result = MessageBox.Show(
                    "Refreshing will discard staged changes. Continue?",
                    "Discard staged changes",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (result != DialogResult.Yes) return;
            }

            await LoadTableAsync(currentTableName, preserveFilters: true);
        }

        private void BtnExportCsv_Click(object? sender, EventArgs e)
        {
            if (currentTable == null || currentTableName == null) return;

            using SaveFileDialog dialog = new SaveFileDialog
            {
                AddExtension = true,
                DefaultExt = "csv",
                FileName = $"{currentTableName}.csv",
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                OverwritePrompt = true
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                List<DataGridViewColumn> columns =
                    CsvGridExporter.GetColumns(gridRows, currentRowIdColumnName);

                CsvGridExporter.WriteToFile(dialog.FileName, gridRows, columns);
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex, $"Exporting table to CSV: {currentTableName}");
                MessageBox.Show($"Unable to export CSV: {ex.Message}", "Export failed",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void TxtRowFilter_TextChanged(object? sender, EventArgs e)
        {
            if (currentTable == null) return;

            currentTable.DefaultView.RowFilter = BuildRowFilter(
                currentTable, txtRowFilter.Text.Trim());
            UpdateTableInfo();
        }

        private async void GridRows_ColumnHeaderMouseClick(
            object? sender,
            DataGridViewCellMouseEventArgs e)
        {
            if (currentTable == null || currentTableName == null ||
                e.ColumnIndex < 0 || e.ColumnIndex >= gridRows.Columns.Count)
            {
                return;
            }

            DataGridViewColumn column = gridRows.Columns[e.ColumnIndex];
            string columnName = column.DataPropertyName;
            if (string.IsNullOrEmpty(columnName) ||
                string.Equals(columnName, currentRowIdColumnName, StringComparison.Ordinal) ||
                currentLargeObjectColumns.Contains(columnName))
            {
                return;
            }

            bool descending = appliedSort.Count > 0 &&
                string.Equals(
                    appliedSort[0].ColumnName,
                    columnName,
                    StringComparison.OrdinalIgnoreCase) &&
                !appliedSort[0].Descending;
            if (isDemoMode)
            {
                appliedSort = new List<SortTerm> { new SortTerm(columnName, descending) };
                currentTable.DefaultView.Sort =
                    $"[{columnName.Replace("]", "]]")}] {(descending ? "DESC" : "ASC")}";
                UpdateSortGlyphs();
                return;
            }
            if (!ConfirmDiscardStagedChanges("Sorting the table"))
            {
                return;
            }

            await LoadTableAsync(
                currentTableName,
                preserveFilters: true,
                requestedSort: new List<SortTerm>
                {
                    new SortTerm(columnName, descending)
                });
        }

        private async void BtnApplyWhere_Click(object? sender, EventArgs e)
        {
            if (currentTable == null || currentTableName == null) return;

            try
            {
                (string Filter, List<SortTerm> Sort) expression =
                    ParseWhereAndOrder(txtWhereFilter.Text, currentTable);
                if (!ConfirmDiscardStagedChanges("Applying the database filter or sort"))
                {
                    return;
                }

                await LoadTableAsync(
                    currentTableName,
                    preserveFilters: true,
                    requestedWhereFilter: expression.Filter,
                    requestedSort: expression.Sort,
                    requestedWhereText: txtWhereFilter.Text);
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex, "Applying table filter or ordering expression");
                MessageBox.Show($"Invalid filter or ordering expression: {ex.Message}", "Filter rows",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static (string Filter, List<SortTerm> Sort) ParseWhereAndOrder(
            string input,
            DataTable table)
        {
            string expression = input.Trim();
            if (expression.Length == 0) return ("", new List<SortTerm>());
            if (expression.Contains(';'))
            {
                throw new FormatException("Semicolons are not allowed in this field.");
            }

            bool hasWhereKeyword = StartsWithKeyword(expression, "WHERE");
            if (hasWhereKeyword)
            {
                expression = expression.Substring("WHERE".Length).TrimStart();
            }

            int orderByIndex = FindOrderByClause(expression);
            string filter = orderByIndex < 0
                ? expression.Trim()
                : expression.Substring(0, orderByIndex).Trim();
            string orderBy = orderByIndex < 0
                ? ""
                : expression.Substring(GetOrderByTermsStart(expression, orderByIndex)).Trim();

            if (hasWhereKeyword && filter.Length == 0)
            {
                throw new FormatException("Enter a condition after WHERE.");
            }
            if (orderByIndex >= 0 && orderBy.Length == 0)
            {
                throw new FormatException("Enter at least one column after ORDER BY.");
            }

            List<SortTerm> sort = NormalizeOrderBy(orderBy, table);
            return (filter, sort);
        }

        private static List<SortTerm> NormalizeOrderBy(string orderBy, DataTable table)
        {
            if (orderBy.Length == 0) return new List<SortTerm>();

            string[] terms = orderBy.Split(',');
            List<SortTerm> sortTerms = new List<SortTerm>(terms.Length);
            foreach (string term in terms)
            {
                string[] parts = term.Split(
                    (char[]?)null, StringSplitOptions.RemoveEmptyEntries) ??
                    Array.Empty<string>();
                if (parts.Length is < 1 or > 2)
                {
                    throw new FormatException(
                        "ORDER BY accepts column names with optional ASC or DESC directions.");
                }

                string direction = parts.Length == 1
                    ? "ASC"
                    : parts[1].ToUpperInvariant();
                if (direction is not "ASC" and not "DESC" ||
                    !IsSimpleColumnIdentifier(parts[0]))
                {
                    throw new FormatException(
                        "ORDER BY accepts column names with optional ASC or DESC directions.");
                }

                DataColumn? column = null;
                foreach (DataColumn candidate in table.Columns)
                {
                    if (string.Equals(
                        candidate.ColumnName,
                        parts[0],
                        StringComparison.OrdinalIgnoreCase))
                    {
                        column = candidate;
                        break;
                    }
                }

                if (column == null)
                {
                    throw new FormatException(
                        $"Column '{parts[0]}' is not present in the loaded table.");
                }

                sortTerms.Add(new SortTerm(column.ColumnName, direction == "DESC"));
            }

            return sortTerms;
        }

        private static bool IsSimpleColumnIdentifier(string value)
        {
            if (value.Length == 0 ||
                !(char.IsLetter(value[0]) || value[0] is '_' or '$' or '#'))
            {
                return false;
            }

            for (int i = 1; i < value.Length; i++)
            {
                if (!(char.IsLetterOrDigit(value[i]) || value[i] is '_' or '$' or '#'))
                {
                    return false;
                }
            }

            return true;
        }

        private static int FindOrderByClause(string expression)
        {
            bool inString = false;
            bool inBracketedIdentifier = false;
            for (int i = 0; i < expression.Length; i++)
            {
                char character = expression[i];
                if (inString)
                {
                    if (character == '\'' &&
                        i + 1 < expression.Length &&
                        expression[i + 1] == '\'')
                    {
                        i++;
                    }
                    else if (character == '\'')
                    {
                        inString = false;
                    }

                    continue;
                }

                if (inBracketedIdentifier)
                {
                    if (character == '\\' && i + 1 < expression.Length)
                    {
                        i++;
                    }
                    else if (character == ']')
                    {
                        inBracketedIdentifier = false;
                    }

                    continue;
                }

                if (character == '\'')
                {
                    inString = true;
                    continue;
                }

                if (character == '[')
                {
                    inBracketedIdentifier = true;
                    continue;
                }

                if (MatchesKeywordAt(expression, i, "ORDER"))
                {
                    int byIndex = i + "ORDER".Length;
                    if (byIndex >= expression.Length ||
                        !char.IsWhiteSpace(expression[byIndex]))
                    {
                        continue;
                    }

                    while (byIndex < expression.Length &&
                        char.IsWhiteSpace(expression[byIndex]))
                    {
                        byIndex++;
                    }

                    if (MatchesKeywordAt(expression, byIndex, "BY"))
                    {
                        return i;
                    }
                }
            }

            return -1;
        }

        private static int GetOrderByTermsStart(string expression, int orderByIndex)
        {
            int index = orderByIndex + "ORDER".Length;
            while (index < expression.Length && char.IsWhiteSpace(expression[index])) index++;
            index += "BY".Length;
            while (index < expression.Length && char.IsWhiteSpace(expression[index])) index++;
            return index;
        }

        private static bool StartsWithKeyword(string expression, string keyword)
        {
            return MatchesKeywordAt(expression, 0, keyword);
        }

        private static bool MatchesKeywordAt(string expression, int index, string keyword)
        {
            if (index < 0 || index + keyword.Length > expression.Length ||
                !expression.AsSpan(index, keyword.Length).Equals(
                    keyword.AsSpan(), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            int end = index + keyword.Length;
            return (index == 0 || !IsIdentifierCharacter(expression[index - 1])) &&
                (end == expression.Length || !IsIdentifierCharacter(expression[end]));
        }

        private static bool IsIdentifierCharacter(char character)
        {
            return char.IsLetterOrDigit(character) || character is '_' or '$' or '#';
        }

        private string BuildRowFilter(DataTable table, string searchText)
        {
            if (searchText.Length == 0) return "";

            StringBuilder escapedSearch = new StringBuilder();
            foreach (char character in searchText)
            {
                switch (character)
                {
                    case '\'':
                        escapedSearch.Append("''");
                        break;
                    case '[':
                        escapedSearch.Append("[[]");
                        break;
                    case '%':
                        escapedSearch.Append("[%]");
                        break;
                    case '*':
                        escapedSearch.Append("[*]");
                        break;
                    default:
                        escapedSearch.Append(character);
                        break;
                }
            }

            List<string> expressions = new List<string>();
            foreach (DataColumn column in table.Columns)
            {
                if (column.DataType != typeof(string) ||
                    currentLargeObjectColumns.Contains(column.ColumnName) ||
                    string.Equals(column.ColumnName, currentRowIdColumnName, StringComparison.Ordinal))
                {
                    continue;
                }

                string escapedColumn = column.ColumnName.Replace("]", "]]");
                expressions.Add($"[{escapedColumn}] LIKE '%{escapedSearch}%'");
            }

            return string.Join(" OR ", expressions);
        }

    }
}

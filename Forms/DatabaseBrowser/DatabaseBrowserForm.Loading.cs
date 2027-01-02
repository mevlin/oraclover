using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;

namespace Oraclover
{
    public partial class DatabaseBrowserForm
    {
        private async void LstTables_SelectedIndexChanged(object? sender, EventArgs e)
        {
            if (committingTableChanges || rebuildingTableList) return;
            if (lstTables.SelectedItem is not TableListEntry selectedTableEntry ||
                selectedTableEntry.TableName == currentTableName)
            {
                return;
            }

            string selectedTable = selectedTableEntry.TableName;
            if (HasStagedChanges())
            {
                DialogResult result = MessageBox.Show(
                    "Discard the staged changes and open another table?",
                    "Discard staged changes",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (result != DialogResult.Yes)
                {
                    RestoreTableSelection();
                    return;
                }
            }

            await LoadTableAsync(selectedTable);
        }

        private async Task LoadTableAsync(
            string tableName,
            bool preserveFilters = false,
            string? requestedWhereFilter = null,
            List<SortTerm>? requestedSort = null,
            string? requestedWhereText = null,
            bool loadAllRows = false)
        {
            if (committingTableChanges || tableLoadCancellation != null) return;

            if (isDemoMode)
            {
                LoadDemoTable(tableName, preserveFilters, requestedSort);
                return;
            }

            string previousTextFilter = preserveFilters ? txtRowFilter.Text : "";
            string previousWhereText = requestedWhereText ??
                (preserveFilters ? txtWhereFilter.Text : "");
            string previousWhereFilter = requestedWhereFilter ??
                (preserveFilters ? appliedWhereFilter : "");
            List<SortTerm> previousSort = requestedSort ??
                (preserveFilters ? new List<SortTerm>(appliedSort) : new List<SortTerm>());

            bool tablesWereEnabled = lstTables.Enabled;
            bool searchWasEnabled = txtSearch.Enabled;
            bool sortWasEnabled = cmbTableSort.Enabled;
            bool toolbarWasEnabled = tableToolbar.Enabled;
            bool actionsWereEnabled = actionPanel.Enabled;
            bool gridWasEnabled = gridRows.Enabled;
            using CancellationTokenSource loadCancellation = new CancellationTokenSource();
            tableLoadCancellation = loadCancellation;
            CancellationToken cancellationToken = loadCancellation.Token;
            btnCancelTableLoad.Enabled = true;
            gridLoadingLabel.Text = "Loading rows...";
            btnLoadAllRows.Enabled = false;
            btnLoadMoreRows.Enabled = false;
            waitingForGridPaint = false;
            gridPaintTimingStarted = 0;
            gridPaintElapsedTicks = 0;
            lstTables.Enabled = false;
            txtSearch.Enabled = false;
            cmbTableSort.Enabled = false;
            tableToolbar.Enabled = false;
            actionPanel.Enabled = false;
            gridRows.Enabled = false;
            gridLoadingPanel.Visible = true;
            gridLoadingPanel.BringToFront();
            UseWaitCursor = true;
            lblTableInfo.Text = $"Loading {tableName}...";
            Stopwatch endToEndTimer = Stopwatch.StartNew();

            try
            {
                var loaded = await Task.Run(async () =>
                {
                    DataTable table = new DataTable();
                    OracleConnection? connection = null;
                    OracleCommand? command = null;
                    DbDataReader? reader = null;
                    TablePageCursor? cursor = null;
                    try
                    {
                        List<string> primaryKeyColumns;
                        List<string> uniqueKeyColumns;
                        List<string> largeObjectColumns = new List<string>();
                        List<string> blobColumns = new List<string>();
                        Dictionary<string, string> columnTypes =
                            new Dictionary<string, string>(StringComparer.Ordinal);
                        string? rowIdColumnName = null;
                        bool hasMoreRows = false;

                        connection = new OracleConnection(connectionString);
                        {
                            Stopwatch connectTimer = Stopwatch.StartNew();
                            await connection.OpenAsync(cancellationToken);
                            RecordLoadTiming("Table data", $"Connect: {tableName}",
                                connectTimer.Elapsed);

                            cancellationToken.ThrowIfCancellationRequested();
                            (primaryKeyColumns, uniqueKeyColumns) = await MeasureLoadAsync(
                                "Table data",
                                $"Load keys: {tableName}",
                                () => LoadKeyColumnsAsync(connection, tableName, cancellationToken),
                                result => $"{result.PrimaryKeyColumns.Count} primary, " +
                                    $"{result.UniqueKeyColumns.Count} unique-key columns");
                            cancellationToken.ThrowIfCancellationRequested();
                            List<(string ColumnName, string DataType)> columns = await MeasureLoadAsync(
                                "Table data",
                                $"Load column definitions: {tableName}",
                                () => LoadTableColumnsAsync(connection, tableName, cancellationToken),
                                result => $"{result.Count:N0} columns");
                            cancellationToken.ThrowIfCancellationRequested();
                            List<string> selectColumns = new List<string>(columns.Count + 1);
                            foreach ((string columnName, string dataType) in columns)
                            {
                                columnTypes.Add(columnName, dataType);
                                if (IsLargeObjectDataType(dataType))
                                {
                                    largeObjectColumns.Add(columnName);
                                    if (dataType == "BLOB") blobColumns.Add(columnName);
                                    string lobIndicator = dataType == "BLOB"
                                        ? "BLOB - right-click to view"
                                        : "CLOB - right-click to view";
                                    selectColumns.Add(
                                        $"CASE WHEN t.{QuoteIdentifier(columnName)} IS NULL " +
                                        $"THEN CAST(NULL AS VARCHAR2(30)) ELSE '{lobIndicator}' END " +
                                        $"AS {QuoteIdentifier(columnName)}");
                                }
                                else
                                {
                                    selectColumns.Add($"t.{QuoteIdentifier(columnName)}");
                                }
                            }

                            if (primaryKeyColumns.Count == 0)
                            {
                                string rowIdSuffix = Guid.NewGuid().ToString("N").ToUpperInvariant();
                                rowIdColumnName = $"ORC_RID_{rowIdSuffix[..22]}";
                                selectColumns.Add(
                                    $"ROWIDTOCHAR(t.ROWID) AS {QuoteIdentifier(rowIdColumnName)}");
                            }
                            string selectFrom =
                                $"SELECT {string.Join(", ", selectColumns)} " +
                                $"FROM {QuoteIdentifier(tableName)} t";

                            string whereClause = previousWhereFilter.Length == 0
                                ? ""
                                : $" WHERE {previousWhereFilter}";
                            List<string> orderTerms = new List<string>(previousSort.Count);
                            foreach (SortTerm term in previousSort)
                            {
                                orderTerms.Add(
                                    $"{QuoteIdentifier(term.ColumnName)} " +
                                    (term.Descending ? "DESC" : "ASC"));
                            }
                            string orderByClause = orderTerms.Count == 0
                                ? ""
                                : $" ORDER BY {string.Join(", ", orderTerms)}";
                            string selectQuery = $"{selectFrom}{whereClause}{orderByClause}";
                            command = new OracleCommand(selectQuery, connection);
                            command.FetchSize = OracleFetchSizeBytes;
                            Stopwatch fetchTimer = Stopwatch.StartNew();
                            reader = await command.ExecuteReaderAsync(cancellationToken);
                            int fetchedRows;
                            if (loadAllRows)
                            {
                                (fetchedRows, hasMoreRows) = await TableRowReader.ReadAsync(
                                    reader, table, null, cancellationToken);
                            }
                            else
                            {
                                cursor = new TablePageCursor(reader, command, connection, MaximumLoadedRows);
                                reader = null;
                                command = null;
                                connection = null;
                                table.Dispose();
                                table = await cursor.ReadPageAsync(cancellationToken);
                                fetchedRows = table.Rows.Count;
                                hasMoreRows = cursor.HasMoreRows;
                                if (!hasMoreRows)
                                {
                                    cursor.Dispose();
                                    cursor = null;
                                }
                            }
                            RecordLoadTiming(
                                "Table data",
                                $"Fetch rows: {tableName}",
                                fetchTimer.Elapsed,
                                $"{fetchedRows:N0} rows fetched, {columns.Count:N0} columns");
                        }

                        cancellationToken.ThrowIfCancellationRequested();
                        return (
                            Table: table,
                            PrimaryKeyColumns: primaryKeyColumns,
                            UniqueKeyColumns: uniqueKeyColumns,
                            ColumnTypes: columnTypes,
                            LargeObjectColumns: largeObjectColumns,
                            BlobColumns: blobColumns,
                            RowIdColumnName: rowIdColumnName,
                            HasMoreRows: hasMoreRows,
                            Cursor: cursor);
                    }
                    catch
                    {
                        cursor?.Dispose();
                        table.Dispose();
                        throw;
                    }
                    finally
                    {
                        reader?.Dispose();
                        command?.Dispose();
                        connection?.Dispose();
                    }
                });

                if (IsDisposed || Disposing || cancellationToken.IsCancellationRequested)
                {
                    loaded.Table.Dispose();
                    loaded.Cursor?.Dispose();
                    cancellationToken.ThrowIfCancellationRequested();
                    return;
                }
                CloseTablePageCursor();
                tablePageCursor = loaded.Cursor;
                SetCurrentTableName(tableName);
                metadataRequestVersion++;
                hasMoreRows = loaded.HasMoreRows;
                exactTableRowCount = hasMoreRows ? null : loaded.Table.Rows.Count;
                totalRowCountPending = hasMoreRows;
                loadedMetadata.Clear();
                loadingMetadata.Clear();
                currentPrimaryKeyColumns = loaded.PrimaryKeyColumns;
                currentUniqueKeyColumns = loaded.UniqueKeyColumns;
                currentColumnTypes = loaded.ColumnTypes;
                currentLargeObjectColumns = new HashSet<string>(
                    loaded.LargeObjectColumns, StringComparer.OrdinalIgnoreCase);
                currentBlobColumns = new HashSet<string>(
                    loaded.BlobColumns, StringComparer.OrdinalIgnoreCase);
                currentRowIdColumnName = loaded.RowIdColumnName;
                cellFormattingTableName = tableName;
                cellFormattingCount = 0;
                cellFormattingElapsedTicks = 0;
                gridPaintTimingStarted = 0;
                gridPaintElapsedTicks = 0;
                waitingForGridPaint = true;
                editingWithoutPrimaryKey = false;
                pendingBlobEdits.Clear();
                gridConstraints.DataSource = null;
                gridTriggers.DataSource = null;
                gridIndexes.DataSource = null;
                gridTableDetails.DataSource = null;
                gridColumns.DataSource = null;
                Stopwatch bindingTimer = Stopwatch.StartNew();
                BindLoadedTable(
                    loaded.Table,
                    previousTextFilter,
                    previousWhereText,
                    previousWhereFilter,
                    previousSort);
                bindingTimer.Stop();
                RecordLoadTiming(
                    "Grid",
                    $"Bind table: {tableName}",
                    bindingTimer.Elapsed,
                    $"{loaded.Table.Rows.Count:N0} rows, " +
                        $"{loaded.Table.Columns.Count:N0} columns");
                UpdateGridPaintTimingState();
                _ = LoadSelectedMetadataAsync();
                _ = PrefetchMetadataAsync(metadataRequestVersion);
                if (hasMoreRows)
                {
                    _ = LoadExactTableRowCountAsync(
                        tableName, previousWhereFilter, metadataRequestVersion);
                }
            }
            catch (Exception ex) when (IsExpectedTableLoadCancellation(ex, cancellationToken))
            {
                if (ex is OracleException { Number: 12537 })
                {
                    AppErrorLog.Write(ex, $"Oracle connection closed while cancelling table load: {tableName}");
                }
                if (!IsDisposed && !Disposing)
                {
                    RestoreTableSelection();
                    UpdateTableInfo();
                }
            }
            catch (Exception ex)
            {
                if (IsDisposed || Disposing) return;
                AppErrorLog.Write(ex, $"Loading table data: {tableName}");
                RestoreTableSelection();
                UpdateTableInfo();
                MessageBox.Show($"Error loading table {tableName}: {ex.Message}", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (tableLoadCancellationCallbacks != null)
                {
                    try
                    {
                        await tableLoadCancellationCallbacks;
                    }
                    catch (Exception ex)
                    {
                        AppErrorLog.Write(ex, $"Cancelling table load: {tableName}");
                    }
                    tableLoadCancellationCallbacks = null;
                }
                tableLoadCancellation = null;
                if (IsDisposed || Disposing) CloseTablePageCursor();
                endToEndTimer.Stop();
                RecordLoadTiming(
                    "Table data",
                    $"End-to-end load: {tableName}",
                    endToEndTimer.Elapsed);
                if (!IsDisposed && !Disposing)
                {
                    lstTables.Enabled = tablesWereEnabled;
                    txtSearch.Enabled = searchWasEnabled;
                    cmbTableSort.Enabled = sortWasEnabled;
                    tableToolbar.Enabled = toolbarWasEnabled;
                    actionPanel.Enabled = actionsWereEnabled;
                    gridRows.Enabled = gridWasEnabled;
                    gridLoadingPanel.Visible = false;
                    btnLoadAllRows.Visible = hasMoreRows;
                    btnLoadAllRows.Enabled = hasMoreRows;
                    btnLoadMoreRows.Visible = hasMoreRows && tablePageCursor != null;
                    btnLoadMoreRows.Enabled = hasMoreRows && tablePageCursor != null;
                    UpdateGridPaintTimingState();
                    gridRows.Invalidate();
                    UseWaitCursor = false;
                }
            }
        }

        private static bool IsExpectedTableLoadCancellation(
            Exception exception, CancellationToken cancellationToken)
        {
            return cancellationToken.IsCancellationRequested &&
                (exception is OperationCanceledException ||
                    exception is OracleException { Number: 1013 or 12537 });
        }

        private async Task<T> MeasureLoadAsync<T>(
            string area,
            string operation,
            Func<Task<T>> action,
            Func<T, string> getDetails)
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            string details = "";
            try
            {
                T result = await action();
                details = getDetails(result);
                return result;
            }
            finally
            {
                RecordLoadTiming(area, operation, stopwatch.Elapsed, details);
            }
        }

        private void BindLoadedTable(
            DataTable table,
            string textFilter,
            string whereText,
            string whereFilter,
            List<SortTerm> sort)
        {
            currentTableChanges?.Dispose();
            currentTable = table;
            // The row reader accepts each loaded row before the tracker is attached.
            currentTableChanges = new ChangedRowsTracker(table, QueueActionButtonsUpdate);
            appliedWhereFilter = whereFilter;
            appliedSort = new List<SortTerm>(sort);
            txtRowFilter.Text = textFilter;
            txtWhereFilter.Text = whereText;
            table.DefaultView.RowFilter = BuildRowFilter(table, textFilter);
            table.DefaultView.Sort = "";
            BindRowsGrid(table);
            foreach (DataGridViewColumn column in gridRows.Columns)
            {
                column.SortMode = currentLargeObjectColumns.Contains(column.DataPropertyName)
                    ? DataGridViewColumnSortMode.NotSortable
                    : DataGridViewColumnSortMode.Programmatic;
                column.HeaderCell.SortGlyphDirection = SortOrder.None;
            }
            UpdateSortGlyphs();
            ApplyColumnStyles(currentPrimaryKeyColumns, currentUniqueKeyColumns);
            if (currentRowIdColumnName != null)
            {
                DataGridViewColumn? rowIdColumn =
                    gridRows.Columns[currentRowIdColumnName];
                if (rowIdColumn != null) rowIdColumn.Visible = false;
            }
            Stopwatch columnLayoutTimer = Stopwatch.StartNew();
            gridRows.AutoResizeColumns(DataGridViewAutoSizeColumnsMode.ColumnHeader);
            columnLayoutTimer.Stop();
            RecordLoadTiming(
                "Grid",
                $"Size columns: {currentTableName}",
                columnLayoutTimer.Elapsed,
                $"{gridRows.Columns.Count:N0} columns");

            bool canEdit = !isDemoMode && currentPrimaryKeyColumns.Count > 0;
            gridRows.ReadOnly = !canEdit && !editingWithoutPrimaryKey;
            btnEnableEditing.Visible =
                !canEdit && currentRowIdColumnName != null && !editingWithoutPrimaryKey;
            UpdateActionButtons();
        }

        private void BindRowsGrid(DataTable table)
        {
            gridRows.DataSource = null;
            gridRows.Columns.Clear();
            gridRows.AutoGenerateColumns = false;

            foreach (DataColumn dataColumn in table.Columns)
            {
                DataGridViewColumn column = dataColumn.DataType == typeof(bool)
                    ? new DataGridViewCheckBoxColumn()
                    : new DataGridViewTextBoxColumn();
                column.Name = dataColumn.ColumnName;
                column.DataPropertyName = dataColumn.ColumnName;
                column.HeaderText = dataColumn.Caption;
                if (IsLargeObjectType(dataColumn.DataType))
                {
                    column.ValueType = typeof(object);
                }
                gridRows.Columns.Add(column);
            }

            tableRowsBinding.DataSource = table;
            gridRows.DataSource = tableRowsBinding;
        }

        private static bool IsLargeObjectType(Type dataType)
        {
            return dataType == typeof(byte[]) ||
                typeof(OracleBlob).IsAssignableFrom(dataType) ||
                typeof(OracleClob).IsAssignableFrom(dataType);
        }

        private void UpdateSortGlyphs()
        {
            if (appliedSort.Count == 0) return;

            SortTerm sort = appliedSort[0];
            foreach (DataGridViewColumn column in gridRows.Columns)
            {
                if (string.Equals(
                    column.DataPropertyName,
                    sort.ColumnName,
                    StringComparison.OrdinalIgnoreCase))
                {
                    column.HeaderCell.SortGlyphDirection = sort.Descending
                        ? SortOrder.Descending
                        : SortOrder.Ascending;
                    return;
                }
            }
        }

        private static async Task<(List<string> PrimaryKeyColumns, List<string> UniqueKeyColumns)>
            LoadKeyColumnsAsync(
                OracleConnection connection, string tableName, CancellationToken cancellationToken)
        {
            List<string> primaryKeyColumns = new List<string>();
            List<string> uniqueKeyColumns = new List<string>();
            using OracleCommand command = new OracleCommand(
                "SELECT cc.COLUMN_NAME, c.CONSTRAINT_TYPE " +
                "FROM USER_CONSTRAINTS c " +
                "JOIN USER_CONS_COLUMNS cc ON cc.CONSTRAINT_NAME = c.CONSTRAINT_NAME " +
                "WHERE c.TABLE_NAME = :tableName AND c.CONSTRAINT_TYPE IN ('P', 'U') " +
                "ORDER BY CASE c.CONSTRAINT_TYPE WHEN 'P' THEN 0 ELSE 1 END, cc.POSITION",
                connection);
            command.BindByName = true;
            command.Parameters.Add("tableName", OracleDbType.Varchar2).Value = tableName;

            using OracleDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                List<string> columns = reader.GetString(1) == "P"
                    ? primaryKeyColumns
                    : uniqueKeyColumns;
                columns.Add(reader.GetString(0));
            }

            return (primaryKeyColumns, uniqueKeyColumns);
        }

        private static async Task<List<(string ColumnName, string DataType)>> LoadTableColumnsAsync(
            OracleConnection connection,
            string tableName,
            CancellationToken cancellationToken)
        {
            List<(string ColumnName, string DataType)> columns =
                new List<(string ColumnName, string DataType)>();
            using OracleCommand command = new OracleCommand(
                "SELECT COLUMN_NAME, DATA_TYPE FROM USER_TAB_COLUMNS " +
                "WHERE TABLE_NAME = :tableName ORDER BY COLUMN_ID",
                connection);
            command.BindByName = true;
            command.Parameters.Add("tableName", OracleDbType.Varchar2).Value = tableName;

            using OracleDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                columns.Add((reader.GetString(0), reader.GetString(1)));
            }

            return columns;
        }

        private static bool IsLargeObjectDataType(string dataType)
        {
            return dataType is "BLOB" or "CLOB" or "NCLOB";
        }

        private async Task LoadExactTableRowCountAsync(
            string tableName,
            string whereFilter,
            int requestVersion)
        {
            try
            {
                long totalRows = await Task.Run(() =>
                {
                    using OracleConnection connection = new OracleConnection(connectionString);
                    MeasureLoad("Row count", $"Connect: {tableName}", () =>
                    {
                        connection.Open();
                        return true;
                    });
                    string whereClause = whereFilter.Length == 0
                        ? ""
                        : $" WHERE {whereFilter}";
                    using OracleCommand command = new OracleCommand(
                        $"SELECT COUNT(*) FROM {QuoteIdentifier(tableName)}{whereClause}",
                        connection);
                    return MeasureLoad("Row count", $"Count rows: {tableName}", () =>
                    {
                        using OracleDataReader reader = command.ExecuteReader();
                        if (!reader.Read())
                        {
                            throw new InvalidOperationException(
                                "The row-count query returned no result.");
                        }
                        return reader.GetInt64(0);
                    }, count => $"{count:N0} matching rows");
                });

                if (!IsCurrentTableRequest(tableName, requestVersion)) return;
                exactTableRowCount = totalRows;
            }
            catch (Exception ex)
            {
                if (!IsCurrentTableRequest(tableName, requestVersion)) return;

                AppErrorLog.Write(ex, $"Counting rows in table: {tableName}");
                MessageBox.Show(
                    $"The first {MaximumLoadedRows} rows loaded, but the exact table row count " +
                        $"could not be retrieved: {ex.Message}",
                    "Row count unavailable",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
            finally
            {
                if (IsCurrentTableRequest(tableName, requestVersion))
                {
                    totalRowCountPending = false;
                    UpdateTableInfo();
                }
            }
        }

        private bool IsCurrentTableRequest(string tableName, int requestVersion)
        {
            return !IsDisposed && !Disposing &&
                requestVersion == metadataRequestVersion &&
                string.Equals(currentTableName, tableName, StringComparison.Ordinal);
        }

    }
}

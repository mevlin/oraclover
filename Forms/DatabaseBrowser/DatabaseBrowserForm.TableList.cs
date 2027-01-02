using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover
{
    public partial class DatabaseBrowserForm
    {
        private async Task LoadTablesAsync(bool preserveSelection = false)
        {
            int requestVersion = ++tableListRequestVersion;
            try
            {
                List<TableListEntry> tables = await Task.Run(() =>
                    MeasureLoad("Tables", "Load table names", () =>
                    {
                        List<TableListEntry> loadedTables = new List<TableListEntry>();
                        using OracleConnection connection = new OracleConnection(connectionString);
                        connection.Open();
                        using OracleCommand command = new OracleCommand(
                            "SELECT TABLE_NAME FROM USER_TABLES ORDER BY TABLE_NAME",
                            connection);
                        using OracleDataReader reader = command.ExecuteReader();
                        while (reader.Read())
                        {
                            loadedTables.Add(new TableListEntry(
                                reader.GetString(0), null, null, false));
                        }
                        return loadedTables;
                    },
                    result => $"{result.Count:N0} tables"));

                if (IsDisposed || Disposing || committingTableChanges ||
                    requestVersion != tableListRequestVersion)
                {
                    return;
                }

                allTables.Clear();
                allTables.AddRange(tables);
                Stopwatch listBindingTimer = Stopwatch.StartNew();
                RebuildTableList(preserveSelection);
                listBindingTimer.Stop();
                RecordLoadTiming(
                    "Tables",
                    "Update table list",
                    listBindingTimer.Elapsed,
                    $"{tables.Count:N0} tables");

                _ = LoadTableStatisticsAsync(requestVersion);
            }
            catch (Exception ex)
            {
                if (IsDisposed || Disposing ||
                    requestVersion != tableListRequestVersion) return;

                AppErrorLog.Write(ex, "Loading table names");
                isConnected = false;
                UpdateConnectionStatus(false);
                MessageBox.Show($"Error loading tables: {ex.Message}", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async Task LoadTableStatisticsAsync(int requestVersion)
        {
            try
            {
                Dictionary<string, TableStatistics> statistics = await Task.Run(() =>
                    MeasureLoad("Tables", "Load row-count and size statistics", () =>
                    {
                        Dictionary<string, TableStatistics> loadedStatistics =
                            new Dictionary<string, TableStatistics>(
                                StringComparer.OrdinalIgnoreCase);
                        using OracleConnection connection =
                            new OracleConnection(connectionString);
                        connection.Open();
                        using OracleCommand command = new OracleCommand(
                            "WITH table_segments AS (" +
                            "SELECT SEGMENT_NAME AS TABLE_NAME, SUM(BYTES) AS ALLOCATED_BYTES " +
                            "FROM USER_SEGMENTS WHERE SEGMENT_TYPE IN " +
                            "('TABLE', 'TABLE PARTITION', 'TABLE SUBPARTITION') " +
                            "GROUP BY SEGMENT_NAME), " +
                            "lob_segments AS (" +
                            "SELECT l.TABLE_NAME, SUM(s.BYTES) AS ALLOCATED_BYTES " +
                            "FROM USER_LOBS l JOIN USER_SEGMENTS s " +
                            "ON s.SEGMENT_NAME IN (l.SEGMENT_NAME, l.INDEX_NAME) " +
                            "GROUP BY l.TABLE_NAME), " +
                            "all_segments AS (" +
                            "SELECT TABLE_NAME, ALLOCATED_BYTES FROM table_segments " +
                            "UNION ALL SELECT TABLE_NAME, ALLOCATED_BYTES FROM lob_segments) " +
                            "SELECT t.TABLE_NAME, t.NUM_ROWS, NVL(SUM(s.ALLOCATED_BYTES), 0) " +
                            "FROM USER_TABLES t LEFT JOIN all_segments s " +
                            "ON s.TABLE_NAME = t.TABLE_NAME " +
                            "GROUP BY t.TABLE_NAME, t.NUM_ROWS ORDER BY t.TABLE_NAME",
                            connection);
                        using OracleDataReader reader = command.ExecuteReader();
                        while (reader.Read())
                        {
                            string tableName = reader.GetString(0);
                            long? estimatedRowCount = reader.IsDBNull(1)
                                ? null
                                : reader.GetInt64(1);
                            loadedStatistics[tableName] = new TableStatistics(
                                estimatedRowCount, reader.GetInt64(2));
                        }
                        return loadedStatistics;
                    },
                    result => $"{result.Count:N0} tables"));

                if (IsDisposed || Disposing || requestVersion != tableListRequestVersion)
                {
                    return;
                }

                Stopwatch updateTimer = Stopwatch.StartNew();
                UpdateTableListStatistics(requestVersion, statistics, failed: false);
                updateTimer.Stop();
                RecordLoadTiming(
                    "Tables",
                    "Update row-count and size labels",
                    updateTimer.Elapsed,
                    $"{statistics.Count:N0} tables");
            }
            catch (Exception ex)
            {
                if (IsDisposed || Disposing ||
                    requestVersion != tableListRequestVersion) return;

                AppErrorLog.Write(ex, "Loading table row-count and size statistics");
                UpdateTableListStatistics(
                    requestVersion,
                    new Dictionary<string, TableStatistics>(
                        StringComparer.OrdinalIgnoreCase),
                    failed: true);
                MessageBox.Show(
                    $"Error loading table row counts and sizes: {ex.Message}",
                    "Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        internal void UpdateTableListStatistics(
            int requestVersion,
            IReadOnlyDictionary<string, TableStatistics> statistics,
            bool failed)
        {
            if (requestVersion != tableListRequestVersion) return;

            for (int i = 0; i < allTables.Count; i++)
            {
                TableListEntry table = allTables[i];
                TableListEntry updated;
                if (statistics.TryGetValue(table.TableName, out TableStatistics? tableStatistics))
                {
                    updated = new TableListEntry(
                        table.TableName,
                        tableStatistics.EstimatedRowCount,
                        tableStatistics.AllocatedBytes,
                        true);
                }
                else
                {
                    updated = new TableListEntry(
                        table.TableName, null, failed ? null : 0, true);
                }

                allTables[i] = updated;
            }

            RebuildTableList();
        }

        private void RebuildTableList(bool preserveSelection = true)
        {
            string? selectedName = preserveSelection
                ? (lstTables.SelectedItem as TableListEntry)?.TableName ?? currentTableName
                : null;
            string searchText = txtSearch.Text.Trim();
            TableListSort sort = cmbTableSort.SelectedItem is TableSortOption option
                ? option.Sort
                : TableListSort.NameAscending;
            List<TableListEntry> visibleTables = new List<TableListEntry>();
            foreach (TableListEntry table in allTables)
            {
                if (table.TableName.Contains(searchText, StringComparison.OrdinalIgnoreCase))
                    visibleTables.Add(table);
            }
            visibleTables.Sort((left, right) => CompareTableEntries(left, right, sort));

            rebuildingTableList = true;
            lstTables.BeginUpdate();
            try
            {
                lstTables.Items.Clear();
                int selectedIndex = -1;
                foreach (TableListEntry table in visibleTables)
                {
                    int index = lstTables.Items.Add(table);
                    if (string.Equals(table.TableName, selectedName, StringComparison.Ordinal))
                        selectedIndex = index;
                }
                if (selectedIndex >= 0) lstTables.SelectedIndex = selectedIndex;
            }
            finally
            {
                lstTables.EndUpdate();
                rebuildingTableList = false;
            }
        }

        private static int CompareTableEntries(
            TableListEntry left, TableListEntry right, TableListSort sort)
        {
            int result = sort switch
            {
                TableListSort.RowsDescending => CompareOptional(left.EstimatedRowCount, right.EstimatedRowCount, true),
                TableListSort.RowsAscending => CompareOptional(left.EstimatedRowCount, right.EstimatedRowCount, false),
                TableListSort.SizeDescending => CompareOptional(left.AllocatedBytes, right.AllocatedBytes, true),
                TableListSort.SizeAscending => CompareOptional(left.AllocatedBytes, right.AllocatedBytes, false),
                TableListSort.NameDescending => CompareTableNames(right.TableName, left.TableName),
                _ => CompareTableNames(left.TableName, right.TableName)
            };
            return result != 0 ? result : CompareTableNames(left.TableName, right.TableName);
        }

        private static int CompareOptional(long? left, long? right, bool descending)
        {
            if (!left.HasValue) return right.HasValue ? 1 : 0;
            if (!right.HasValue) return -1;
            return descending
                ? right.Value.CompareTo(left.Value)
                : left.Value.CompareTo(right.Value);
        }

        private static int CompareTableNames(string left, string right)
        {
            int result = StringComparer.OrdinalIgnoreCase.Compare(left, right);
            return result != 0 ? result : StringComparer.Ordinal.Compare(left, right);
        }

        private void LstTables_DrawItem(object? sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= lstTables.Items.Count ||
                lstTables.Items[e.Index] is not TableListEntry tableEntry)
            {
                return;
            }

            e.DrawBackground();
            Font itemFont = e.Font ?? lstTables.Font;
            int textLeft = e.Bounds.Left + 4;
            int textWidth = Math.Max(0, e.Bounds.Width - 8);
            Rectangle nameBounds = new Rectangle(
                textLeft, e.Bounds.Top + 2, textWidth, itemFont.Height);
            TextRenderer.DrawText(
                e.Graphics,
                tableEntry.TableName,
                itemFont,
                nameBounds,
                e.ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);

            string details;
            if (isDemoMode)
            {
                details = $"Rows: {tableEntry.EstimatedRowCount:N0}  |  Fictional data";
            }
            else if (!tableEntry.StatisticsLoaded)
            {
                details = "Rows: ...  |  Allocated data: ...";
            }
            else if (!tableEntry.AllocatedBytes.HasValue)
            {
                details = "Statistics unavailable";
            }
            else
            {
                string rowCount = tableEntry.EstimatedRowCount.HasValue
                    ? $"Rows: ~{tableEntry.EstimatedRowCount.Value:N0}"
                    : "Rows: no statistics";
                details =
                    $"{rowCount}  |  Allocated data: " +
                    FormatStorageSize(tableEntry.AllocatedBytes.Value);
            }
            using Font detailFont = new Font(
                itemFont.FontFamily, Math.Max(7F, itemFont.Size - 1F), FontStyle.Regular);
            Rectangle detailsBounds = new Rectangle(
                textLeft,
                nameBounds.Bottom,
                textWidth,
                Math.Max(0, e.Bounds.Bottom - nameBounds.Bottom));
            Color detailColor = (e.State & DrawItemState.Selected) != 0
                ? e.ForeColor
                : SystemColors.GrayText;
            TextRenderer.DrawText(
                e.Graphics,
                details,
                detailFont,
                detailsBounds,
                detailColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            e.DrawFocusRectangle();
        }

        private static string FormatStorageSize(long bytes)
        {
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            double size = Math.Max(0, bytes);
            int unitIndex = 0;
            while (size >= 1024 && unitIndex < units.Length - 1)
            {
                size /= 1024;
                unitIndex++;
            }

            return unitIndex == 0
                ? $"{size:N0} {units[unitIndex]}"
                : $"{size:0.##} {units[unitIndex]}";
        }

    }
}

using System;
using System.Data;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows.Forms;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover
{
    public partial class DatabaseBrowserForm
    {
        private void TabTableView_SelectedIndexChanged(object? sender, EventArgs e)
        {
            UpdateGridPaintTimingState();
            _ = LoadSelectedMetadataAsync();
        }

        private async Task LoadSelectedMetadataAsync()
        {
            if (currentTableName == null || tabTableView.SelectedTab == null) return;
            if (isDemoMode)
            {
                if (currentTable != null)
                {
                    if (tabTableView.SelectedTab == tabColumns)
                        gridColumns.DataSource = DemoData.CreateColumnMetadata(currentTable);
                    else if (tabTableView.SelectedTab == tabConstraints)
                        gridConstraints.DataSource = DemoData.CreateMetadata(currentTable, "Constraints");
                    else if (tabTableView.SelectedTab == tabTriggers)
                        gridTriggers.DataSource = DemoData.CreateMetadata(currentTable, "Triggers");
                    else if (tabTableView.SelectedTab == tabIndexes)
                        gridIndexes.DataSource = DemoData.CreateMetadata(currentTable, "Indexes");
                    else if (tabTableView.SelectedTab == tabDetails)
                        gridTableDetails.DataSource = DemoData.CreateMetadata(currentTable, "Details");
                }
                return;
            }

            (DataGridView Grid, string Query)? metadata =
                GetMetadataRequest(tabTableView.SelectedTab);
            if (metadata == null) return;

            string tableName = currentTableName;
            string key = tabTableView.SelectedTab.Name;
            string tabName = tabTableView.SelectedTab.Text;
            int requestVersion = metadataRequestVersion;
            if (loadedMetadata.Contains(key) || !loadingMetadata.Add(key)) return;

            try
            {
                DataTable results = await Task.Run(() =>
                {
                    using OracleConnection connection = new OracleConnection(connectionString);
                    MeasureLoad("Metadata", $"Connect for {tabName}: {tableName}", () =>
                    {
                        connection.Open();
                        return true;
                    });
                    return MeasureLoad(
                        "Metadata",
                        $"Fetch {tabName}: {tableName}",
                        () => LoadMetadataTable(
                            connection, tableName, metadata.Value.Query),
                        table => $"{table.Rows.Count:N0} rows, " +
                            $"{table.Columns.Count:N0} columns");
                });

                if (IsDisposed || Disposing ||
                    requestVersion != metadataRequestVersion ||
                    !string.Equals(currentTableName, tableName, StringComparison.Ordinal))
                {
                    return;
                }

                Stopwatch bindingTimer = Stopwatch.StartNew();
                metadata.Value.Grid.DataSource = results;
                bindingTimer.Stop();
                RecordLoadTiming(
                    "Metadata grid",
                    $"Bind {tabName}: {tableName}",
                    bindingTimer.Elapsed,
                    $"{results.Rows.Count:N0} rows, {results.Columns.Count:N0} columns");
                loadedMetadata.Add(key);
            }
            catch (Exception ex)
            {
                if (IsDisposed || Disposing ||
                    requestVersion != metadataRequestVersion ||
                    !string.Equals(currentTableName, tableName, StringComparison.Ordinal))
                {
                    return;
                }

                AppErrorLog.Write(
                    ex,
                    $"Loading metadata for {tableName} tab " +
                        $"{tabTableView.SelectedTab?.Text ?? "unknown"}");
                MessageBox.Show(
                    $"Unable to load {tabTableView.SelectedTab?.Text ?? "table"} metadata: {ex.Message}",
                    "Table metadata",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                if (requestVersion == metadataRequestVersion)
                {
                    loadingMetadata.Remove(key);
                }
            }
        }

        private (DataGridView Grid, string Query)? GetMetadataRequest(TabPage tab)
        {
            if (tab == tabConstraints)
            {
                return (gridConstraints,
                    "SELECT c.CONSTRAINT_NAME, " +
                    "CASE c.CONSTRAINT_TYPE WHEN 'P' THEN 'PRIMARY KEY' " +
                    "WHEN 'U' THEN 'UNIQUE' WHEN 'R' THEN 'FOREIGN KEY' " +
                    "WHEN 'C' THEN 'CHECK' ELSE c.CONSTRAINT_TYPE END AS CONSTRAINT_TYPE, " +
                    "c.STATUS, c.VALIDATED, cc.COLUMN_NAME, cc.POSITION, " +
                    "r.OWNER AS REFERENCED_OWNER, r.TABLE_NAME AS REFERENCED_TABLE " +
                    "FROM USER_CONSTRAINTS c " +
                    "LEFT JOIN USER_CONS_COLUMNS cc ON cc.CONSTRAINT_NAME = c.CONSTRAINT_NAME " +
                    "AND cc.TABLE_NAME = c.TABLE_NAME " +
                    "LEFT JOIN ALL_CONSTRAINTS r ON r.OWNER = c.R_OWNER " +
                    "AND r.CONSTRAINT_NAME = c.R_CONSTRAINT_NAME " +
                    "WHERE c.TABLE_NAME = :tableName " +
                    "ORDER BY c.CONSTRAINT_NAME, cc.POSITION");
            }

            if (tab == tabTriggers)
            {
                return (gridTriggers,
                    "SELECT TRIGGER_NAME, TRIGGER_TYPE, TRIGGERING_EVENT, STATUS, " +
                    "WHEN_CLAUSE, DESCRIPTION " +
                    "FROM USER_TRIGGERS WHERE TABLE_NAME = :tableName " +
                    "ORDER BY TRIGGER_NAME");
            }

            if (tab == tabIndexes)
            {
                return (gridIndexes,
                    "SELECT i.INDEX_NAME, i.UNIQUENESS, i.STATUS, i.INDEX_TYPE, " +
                    "i.TABLESPACE_NAME, c.COLUMN_NAME, c.COLUMN_POSITION, c.DESCEND " +
                    "FROM USER_INDEXES i " +
                    "LEFT JOIN USER_IND_COLUMNS c ON c.INDEX_NAME = i.INDEX_NAME " +
                    "AND c.TABLE_NAME = i.TABLE_NAME " +
                    "WHERE i.TABLE_NAME = :tableName " +
                    "ORDER BY i.INDEX_NAME, c.COLUMN_POSITION");
            }

            if (tab == tabDetails)
            {
                return (gridTableDetails,
                    "SELECT t.TABLE_NAME, t.TABLESPACE_NAME, t.NUM_ROWS, t.BLOCKS, " +
                    "t.AVG_ROW_LEN, t.LAST_ANALYZED, t.PARTITIONED, t.TEMPORARY, " +
                    "t.IOT_TYPE, c.COMMENTS " +
                    "FROM USER_TABLES t " +
                    "LEFT JOIN USER_TAB_COMMENTS c ON c.TABLE_NAME = t.TABLE_NAME " +
                    "WHERE t.TABLE_NAME = :tableName");
            }

            if (tab == tabColumns)
            {
                return (gridColumns,
                    "SELECT c.COLUMN_ID, c.COLUMN_NAME, c.DATA_TYPE, c.DATA_LENGTH, " +
                    "c.DATA_PRECISION, c.DATA_SCALE, c.CHAR_LENGTH, c.CHAR_USED, " +
                    "c.NULLABLE, c.DATA_DEFAULT, " +
                    "CASE WHEN EXISTS (SELECT 1 FROM USER_CONSTRAINTS k " +
                    "JOIN USER_CONS_COLUMNS kc ON kc.CONSTRAINT_NAME = k.CONSTRAINT_NAME " +
                    "WHERE k.TABLE_NAME = c.TABLE_NAME AND kc.TABLE_NAME = c.TABLE_NAME " +
                    "AND kc.COLUMN_NAME = c.COLUMN_NAME AND k.CONSTRAINT_TYPE = 'P') " +
                    "THEN 'YES' ELSE 'NO' END AS PRIMARY_KEY, " +
                    "CASE WHEN EXISTS (SELECT 1 FROM USER_CONSTRAINTS k " +
                    "JOIN USER_CONS_COLUMNS kc ON kc.CONSTRAINT_NAME = k.CONSTRAINT_NAME " +
                    "WHERE k.TABLE_NAME = c.TABLE_NAME AND kc.TABLE_NAME = c.TABLE_NAME " +
                    "AND kc.COLUMN_NAME = c.COLUMN_NAME AND k.CONSTRAINT_TYPE = 'R') " +
                    "THEN 'YES' ELSE 'NO' END AS FOREIGN_KEY, cc.COMMENTS " +
                    "FROM USER_TAB_COLUMNS c " +
                    "LEFT JOIN USER_COL_COMMENTS cc ON cc.TABLE_NAME = c.TABLE_NAME " +
                    "AND cc.COLUMN_NAME = c.COLUMN_NAME " +
                    "WHERE c.TABLE_NAME = :tableName ORDER BY c.COLUMN_ID");
            }

            return null;
        }

        private static DataTable LoadMetadataTable(
            OracleConnection connection,
            string tableName,
            string query)
        {
            DataTable table = new DataTable();
            using OracleCommand command = new OracleCommand(query, connection);
            command.BindByName = true;
            command.Parameters.Add("tableName", OracleDbType.Varchar2).Value = tableName;
            using OracleDataAdapter adapter = new OracleDataAdapter(command);
            adapter.Fill(table);
            return table;
        }

    }
}

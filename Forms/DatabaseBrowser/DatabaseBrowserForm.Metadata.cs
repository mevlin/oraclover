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
        private void TabTableView_SelectedIndexChanged(object? sender, EventArgs e)
        {
            UpdateGridPaintTimingState();
            _ = LoadSelectedMetadataAsync();
        }

        private Task LoadSelectedMetadataAsync()
        {
            TabPage? tab = tabTableView.SelectedTab;
            return tab == null ? Task.CompletedTask : LoadMetadataAsync(tab, prefetch: false);
        }

        private async Task PrefetchMetadataAsync(int requestVersion)
        {
            await metadataPrefetchLock.WaitAsync();
            try
            {
                foreach (TabPage tab in new[] { tabColumns, tabConstraints, tabTriggers })
                {
                    if (IsDisposed || Disposing || requestVersion != metadataRequestVersion)
                        return;
                    await LoadMetadataAsync(tab, prefetch: true);
                }
            }
            finally
            {
                metadataPrefetchLock.Release();
            }
        }

        private async Task LoadMetadataAsync(TabPage tab, bool prefetch)
        {
            if (currentTableName == null) return;
            if (isDemoMode)
            {
                if (currentTable != null)
                {
                    if (tab == tabColumns)
                        gridColumns.DataSource = DemoData.CreateColumnMetadata(currentTable);
                    else if (tab == tabConstraints)
                        gridConstraints.DataSource = DemoData.CreateMetadata(currentTable, "Constraints");
                    else if (tab == tabTriggers)
                        gridTriggers.DataSource = DemoData.CreateMetadata(currentTable, "Triggers");
                    else if (tab == tabIndexes)
                        gridIndexes.DataSource = DemoData.CreateMetadata(currentTable, "Indexes");
                    else if (tab == tabDetails)
                        gridTableDetails.DataSource = DemoData.CreateMetadata(currentTable, "Details");
                }
                return;
            }

            (DataGridView Grid, string Query)? metadata =
                GetMetadataRequest(tab);
            if (metadata == null) return;

            string tableName = currentTableName;
            string key = tab.Name;
            string tabName = tab.Text;
            int requestVersion = metadataRequestVersion;
            bool resolveConstraintReferences = tab == tabConstraints;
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
                            connection, tableName, metadata.Value.Query,
                            resolveConstraintReferences),
                        table => $"{table.Rows.Count:N0} rows, " +
                            $"{table.Columns.Count:N0} columns");
                });

                if (IsDisposed || Disposing ||
                    requestVersion != metadataRequestVersion ||
                    !string.Equals(currentTableName, tableName, StringComparison.Ordinal))
                {
                    results.Dispose();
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
                    $"Loading metadata for {tableName} tab {tabName}");
                if (!prefetch || tabTableView.SelectedTab == tab)
                {
                    MessageBox.Show(
                        $"Unable to load {tabName} metadata: {ex.Message}",
                        "Table metadata",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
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
                    "r.OWNER AS REFERENCED_OWNER, r.TABLE_NAME AS REFERENCED_TABLE, " +
                    "c.R_OWNER AS INTERNAL_REF_OWNER, " +
                    "c.R_CONSTRAINT_NAME AS INTERNAL_REF_NAME " +
                    "FROM USER_CONSTRAINTS c " +
                    "LEFT JOIN USER_CONS_COLUMNS cc ON cc.CONSTRAINT_NAME = c.CONSTRAINT_NAME " +
                    "AND cc.TABLE_NAME = c.TABLE_NAME " +
                    "LEFT JOIN USER_CONSTRAINTS r ON r.OWNER = c.R_OWNER " +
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
            string query,
            bool resolveConstraintReferences)
        {
            DataTable table = new DataTable();
            try
            {
                using OracleCommand command = new OracleCommand(query, connection);
                command.BindByName = true;
                command.Parameters.Add("tableName", OracleDbType.Varchar2).Value = tableName;
                using OracleDataAdapter adapter = new OracleDataAdapter(command);
                adapter.Fill(table);
                if (resolveConstraintReferences)
                    ResolveConstraintReferences(connection, table);
                return table;
            }
            catch
            {
                table.Dispose();
                throw;
            }
        }

        private static void ResolveConstraintReferences(OracleConnection connection, DataTable table)
        {
            var references = new Dictionary<(string Owner, string Name), (object Owner, object Table)>();
            foreach (DataRow row in table.Rows)
            {
                if (row["REFERENCED_OWNER"] != DBNull.Value ||
                    row["INTERNAL_REF_OWNER"] is not string owner ||
                    row["INTERNAL_REF_NAME"] is not string name)
                {
                    continue;
                }

                var key = (owner, name);
                if (!references.TryGetValue(key, out var reference))
                {
                    using OracleCommand lookup = new OracleCommand(
                        "SELECT OWNER, TABLE_NAME FROM ALL_CONSTRAINTS " +
                        "WHERE OWNER = :owner AND CONSTRAINT_NAME = :name", connection);
                    lookup.BindByName = true;
                    lookup.Parameters.Add("owner", OracleDbType.Varchar2).Value = owner;
                    lookup.Parameters.Add("name", OracleDbType.Varchar2).Value = name;
                    using OracleDataReader reader = lookup.ExecuteReader();
                    reference = reader.Read()
                        ? (reader.GetValue(0), reader.GetValue(1))
                        : (DBNull.Value, DBNull.Value);
                    references.Add(key, reference);
                }
                row["REFERENCED_OWNER"] = reference.Owner;
                row["REFERENCED_TABLE"] = reference.Table;
            }
            table.Columns.Remove("INTERNAL_REF_OWNER");
            table.Columns.Remove("INTERNAL_REF_NAME");
        }

    }
}

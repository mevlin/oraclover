using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover
{
    public partial class DatabaseBrowserForm : Form
    {
        private readonly string connectionString;
        private readonly List<string> allTables = new List<string>();
        private DataTable? currentTable;
        private string? currentTableName;
        private List<string> currentPrimaryKeyColumns = new List<string>();

        public DatabaseBrowserForm(string connectionString)
        {
            InitializeComponent();
            this.connectionString = connectionString;

            Version? appVersion = Assembly.GetExecutingAssembly().GetName().Version;
            string versionText = appVersion != null
                ? $"{appVersion.Major}.{appVersion.Minor}.{appVersion.Build}"
                : "";
            Text = $"Oraclover {versionText}";

            string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "icon.ico");
            if (File.Exists(iconPath)) Icon = new Icon(iconPath);

            bool isConnected = TestConnection();
            UpdateConnectionStatus(isConnected);
            if (isConnected) LoadTables();

            lstTables.SelectedIndexChanged += LstTables_SelectedIndexChanged;
            btnCommit.Click += BtnCommit_Click;
            btnRollback.Click += BtnRollback_Click;
            gridRows.CellValueChanged += GridRows_CellValueChanged;
            FormClosing += DatabaseBrowserForm_FormClosing;
        }

        private bool TestConnection()
        {
            try
            {
                using OracleConnection connection = new OracleConnection(connectionString);
                connection.Open();
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void UpdateConnectionStatus(bool isConnected)
        {
            lblStatus.BackColor = isConnected ? System.Drawing.Color.Green : System.Drawing.Color.Red;
            lblStatus.ForeColor = System.Drawing.Color.Black;
            lblStatus.Text = isConnected ? "Connected" : "Disconnected";
        }

        private void LoadTables()
        {
            try
            {
                allTables.Clear();
                lstTables.Items.Clear();

                using OracleConnection connection = new OracleConnection(connectionString);
                connection.Open();
                using OracleCommand command = new OracleCommand(
                    "SELECT TABLE_NAME FROM USER_TABLES ORDER BY TABLE_NAME", connection);
                using OracleDataReader reader = command.ExecuteReader();
                while (reader.Read())
                {
                    string tableName = reader.GetString(0);
                    allTables.Add(tableName);
                    lstTables.Items.Add(tableName);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error loading tables: {ex.Message}", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void LstTables_SelectedIndexChanged(object? sender, EventArgs e)
        {
            if (lstTables.SelectedItem is not string selectedTable ||
                selectedTable == currentTableName)
            {
                return;
            }

            if (HasStagedChanges())
            {
                DialogResult result = MessageBox.Show(
                    "Discard the staged edits and open another table?",
                    "Discard staged edits",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (result != DialogResult.Yes)
                {
                    RestoreTableSelection();
                    return;
                }
            }

            LoadTable(selectedTable);
        }

        private void LoadTable(string tableName)
        {
            try
            {
                DataTable table = new DataTable();
                List<string> primaryKeyColumns;

                using (OracleConnection connection = new OracleConnection(connectionString))
                {
                    connection.Open();

                    using OracleCommand command = new OracleCommand(
                        $"SELECT * FROM {QuoteIdentifier(tableName)}", connection);
                    using OracleDataAdapter adapter = new OracleDataAdapter(command);
                    adapter.Fill(table);

                    primaryKeyColumns = LoadPrimaryKeyColumns(connection, tableName);
                }

                currentTable = table;
                currentTableName = tableName;
                currentPrimaryKeyColumns = primaryKeyColumns;
                gridRows.DataSource = table;

                foreach (DataGridViewColumn column in gridRows.Columns)
                {
                    column.ReadOnly = currentPrimaryKeyColumns.Contains(column.Name);
                }

                bool canEdit = currentPrimaryKeyColumns.Count > 0;
                gridRows.ReadOnly = !canEdit;
                lblTableInfo.Text = canEdit
                    ? $"{tableName} — {table.Columns.Count} columns, {table.Rows.Count} rows"
                    : $"{tableName} — {table.Columns.Count} columns, {table.Rows.Count} rows (read-only: no primary key)";

                if (!canEdit)
                {
                    MessageBox.Show(
                        $"Table {tableName} has no primary key. It is shown read-only because rows cannot be updated safely.",
                        "Table is read-only",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }

                UpdateActionButtons();
            }
            catch (Exception ex)
            {
                RestoreTableSelection();
                MessageBox.Show($"Error loading table {tableName}: {ex.Message}", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static List<string> LoadPrimaryKeyColumns(OracleConnection connection, string tableName)
        {
            List<string> columns = new List<string>();
            using OracleCommand command = new OracleCommand(
                "SELECT cc.COLUMN_NAME " +
                "FROM USER_CONSTRAINTS c " +
                "JOIN USER_CONS_COLUMNS cc ON cc.CONSTRAINT_NAME = c.CONSTRAINT_NAME " +
                "WHERE c.TABLE_NAME = :tableName AND c.CONSTRAINT_TYPE = 'P' " +
                "ORDER BY cc.POSITION",
                connection);
            command.BindByName = true;
            command.Parameters.Add("tableName", OracleDbType.Varchar2).Value = tableName;

            using OracleDataReader reader = command.ExecuteReader();
            while (reader.Read())
            {
                columns.Add(reader.GetString(0));
            }

            return columns;
        }

        private void BtnCommit_Click(object? sender, EventArgs e)
        {
            if (!gridRows.EndEdit())
            {
                MessageBox.Show("The current cell value is invalid. Correct it or roll back the edits.",
                    "Cannot commit", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (currentTable == null || currentTableName == null ||
                currentPrimaryKeyColumns.Count == 0)
            {
                return;
            }

            DataRow[] changedRows = currentTable.Select(
                null, null, DataViewRowState.ModifiedCurrent);
            if (changedRows.Length == 0) return;

            try
            {
                using OracleConnection connection = new OracleConnection(connectionString);
                connection.Open();
                using OracleTransaction transaction = connection.BeginTransaction();

                try
                {
                    foreach (DataRow row in changedRows)
                    {
                        UpdateRow(connection, transaction, currentTableName,
                            currentPrimaryKeyColumns, row);
                    }

                    transaction.Commit();
                    currentTable.AcceptChanges();
                    lblTableInfo.Text =
                        $"{currentTableName} — {currentTable.Columns.Count} columns, {currentTable.Rows.Count} rows";
                    UpdateActionButtons();
                    MessageBox.Show("Changes committed.", "Commit complete",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    string message = ex.Message;
                    try
                    {
                        transaction.Rollback();
                    }
                    catch (Exception rollbackException)
                    {
                        message += $"{Environment.NewLine}Rollback failed: {rollbackException.Message}";
                    }

                    MessageBox.Show($"The changes were not committed: {message}", "Commit failed",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Unable to commit changes: {ex.Message}", "Commit failed",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void UpdateRow(
            OracleConnection connection,
            OracleTransaction transaction,
            string tableName,
            IReadOnlyList<string> primaryKeyColumns,
            DataRow row)
        {
            List<string> setClauses = new List<string>();
            List<OracleParameter> parameters = new List<OracleParameter>();

            foreach (DataColumn column in row.Table.Columns)
            {
                if (row[column, DataRowVersion.Current].Equals(row[column, DataRowVersion.Original]))
                {
                    continue;
                }

                string parameterName = $"value{parameters.Count}";
                setClauses.Add($"{QuoteIdentifier(column.ColumnName)} = :{parameterName}");
                parameters.Add(new OracleParameter(parameterName, row[column, DataRowVersion.Current]));
            }

            if (setClauses.Count == 0) return;

            List<string> whereClauses = new List<string>();
            foreach (string keyColumn in primaryKeyColumns)
            {
                object originalValue = row[keyColumn, DataRowVersion.Original];
                string quotedColumn = QuoteIdentifier(keyColumn);
                if (originalValue == DBNull.Value)
                {
                    whereClauses.Add($"{quotedColumn} IS NULL");
                }
                else
                {
                    string parameterName = $"key{parameters.Count}";
                    whereClauses.Add($"{quotedColumn} = :{parameterName}");
                    parameters.Add(new OracleParameter(parameterName, originalValue));
                }
            }

            using OracleCommand command = new OracleCommand(
                $"UPDATE {QuoteIdentifier(tableName)} SET {string.Join(", ", setClauses)} " +
                $"WHERE {string.Join(" AND ", whereClauses)}",
                connection);
            command.Transaction = transaction;
            command.BindByName = true;
            command.Parameters.AddRange(parameters.ToArray());

            int affectedRows = command.ExecuteNonQuery();
            if (affectedRows != 1)
            {
                throw new InvalidOperationException(
                    $"Expected to update one row in {tableName}, but the database reported {affectedRows}.");
            }
        }

        private void BtnRollback_Click(object? sender, EventArgs e)
        {
            gridRows.CancelEdit();
            if (currentTable == null) return;

            currentTable.RejectChanges();
            gridRows.Refresh();
            UpdateActionButtons();
        }

        private void GridRows_CellValueChanged(object? sender, DataGridViewCellEventArgs e)
        {
            UpdateActionButtons();
        }

        private bool HasStagedChanges()
        {
            gridRows.EndEdit();
            return currentTable?.GetChanges(DataRowState.Modified) != null;
        }

        private void UpdateActionButtons()
        {
            bool canCommit = currentTable != null &&
                currentPrimaryKeyColumns.Count > 0 &&
                currentTable.GetChanges(DataRowState.Modified) != null;
            btnCommit.Enabled = canCommit;
            btnRollback.Enabled = canCommit;
        }

        private void RestoreTableSelection()
        {
            if (currentTableName == null) return;

            for (int i = 0; i < lstTables.Items.Count; i++)
            {
                if (string.Equals(lstTables.Items[i]?.ToString(), currentTableName,
                    StringComparison.OrdinalIgnoreCase))
                {
                    lstTables.SelectedIndex = i;
                    return;
                }
            }
        }

        private void DatabaseBrowserForm_FormClosing(object? sender, FormClosingEventArgs e)
        {
            if (!HasStagedChanges()) return;

            DialogResult result = MessageBox.Show(
                "There are edits that have not been committed. Discard them and close?",
                "Uncommitted edits",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes) e.Cancel = true;
        }

        private static string QuoteIdentifier(string identifier)
        {
            return $"\"{identifier.Replace("\"", "\"\"")}\"";
        }
    }
}

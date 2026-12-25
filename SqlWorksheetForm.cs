using System;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover
{
    public sealed class SqlWorksheetForm : Form
    {
        private readonly string connectionString;
        private readonly TextBox sqlEditor;
        private readonly DataGridView resultsGrid;
        private readonly Label statusLabel;
        private readonly Button runButton;
        private readonly Button commitButton;
        private readonly Button rollbackButton;
        private readonly Button historyButton;
        private readonly Button favoritesButton;
        private readonly Button saveFavoriteButton;
        private readonly ProgressBar activity;
        private readonly System.Windows.Forms.Timer activityTimer = new System.Windows.Forms.Timer();
        private readonly Stopwatch operationTime = new Stopwatch();
        private string operationName = "";
        private bool busy;
        private bool closeAfterRollback;
        private OracleConnection? transactionConnection;
        private OracleTransaction? pendingTransaction;

        public SqlWorksheetForm(string connectionString)
        {
            this.connectionString = connectionString;
            Text = "SQL Worksheet";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1050, 720);
            MinimumSize = new Size(750, 520);
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;

            sqlEditor = new TextBox
            {
                AcceptsReturn = true,
                AcceptsTab = true,
                Dock = DockStyle.Fill,
                Font = new Font("Consolas", 10F),
                Multiline = true,
                PlaceholderText = "Enter one Oracle SQL statement...",
                ScrollBars = ScrollBars.Both,
                WordWrap = false
            };

            runButton = new Button
            {
                AutoSize = true,
                Text = "Run SQL",
                UseVisualStyleBackColor = true
            };
            commitButton = new Button
            {
                AutoSize = true,
                Enabled = false,
                Text = "Commit",
                UseVisualStyleBackColor = true
            };
            rollbackButton = new Button
            {
                AutoSize = true,
                Enabled = false,
                Text = "Rollback",
                UseVisualStyleBackColor = true
            };
            historyButton = new Button { AutoSize = true, Text = "History..." };
            favoritesButton = new Button { AutoSize = true, Text = "Favorites..." };
            saveFavoriteButton = new Button { AutoSize = true, Text = "Save favorite" };
            activity = new ProgressBar
            {
                Style = ProgressBarStyle.Marquee,
                MarqueeAnimationSpeed = 30,
                Visible = false,
                Width = 90,
                Height = 20,
                Margin = new Padding(12, 6, 3, 3)
            };

            FlowLayoutPanel commands = new FlowLayoutPanel
            {
                AutoSize = false,
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                Padding = new Padding(4),
                WrapContents = false
            };
            commands.Controls.Add(runButton);
            commands.Controls.Add(commitButton);
            commands.Controls.Add(rollbackButton);
            commands.Controls.Add(historyButton);
            commands.Controls.Add(favoritesButton);
            commands.Controls.Add(saveFavoriteButton);
            commands.Controls.Add(activity);

            resultsGrid = new DataGridView
            {
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
                Dock = DockStyle.Fill,
                ReadOnly = true,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect
            };

            statusLabel = new Label
            {
                AutoEllipsis = true,
                Dock = DockStyle.Fill,
                Padding = new Padding(6, 0, 0, 0),
                Text = "Ready",
                TextAlign = ContentAlignment.MiddleLeft
            };

            TableLayoutPanel layout = new TableLayoutPanel
            {
                ColumnCount = 1,
                Dock = DockStyle.Fill,
                RowCount = 4
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 190F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            layout.Controls.Add(sqlEditor, 0, 0);
            layout.Controls.Add(commands, 0, 1);
            layout.Controls.Add(resultsGrid, 0, 2);
            layout.Controls.Add(statusLabel, 0, 3);
            Controls.Add(layout);

            runButton.Click += RunButton_Click;
            commitButton.Click += CommitButton_Click;
            rollbackButton.Click += RollbackButton_Click;
            historyButton.Click += (_, _) => ShowSqlLibrary(false);
            favoritesButton.Click += (_, _) => ShowSqlLibrary(true);
            saveFavoriteButton.Click += (_, _) => SaveFavorite();
            activityTimer.Interval = 250;
            activityTimer.Tick += (_, _) => UpdateActivityStatus();
            Disposed += (_, _) => activityTimer.Dispose();
            sqlEditor.KeyDown += (_, e) =>
            {
                if (e.Control && e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    RunButton_Click(runButton, EventArgs.Empty);
                }
            };
            FormClosing += SqlWorksheetForm_FormClosing;
        }

        private async void RunButton_Click(object? sender, EventArgs e)
        {
            if (busy) return;
            string statement;
            SqlStatementKind kind;
            try
            {
                statement = NormalizeStatement(sqlEditor.Text);
                kind = ClassifyStatement(statement);
                if (kind == SqlStatementKind.TransactionControl)
                {
                    throw new InvalidOperationException(
                        "Use the worksheet's Commit and Rollback buttons for transaction control.");
                }
                if (kind == SqlStatementKind.Ddl && pendingTransaction != null)
                    throw new InvalidOperationException(
                        "Resolve pending DML with Commit or Rollback before running DDL. Oracle commits DDL implicitly.");
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex, "Executing SQL worksheet statement");
                statusLabel.Text = "SQL failed.";
                MessageBox.Show(this, $"Unable to run SQL: {ex.Message}", "SQL Worksheet",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (kind == SqlStatementKind.Ddl && MessageBox.Show(this,
                "Oracle commits DDL implicitly. This statement cannot be undone with Rollback. Continue?",
                "Execute DDL", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

            try
            {
                LocalDataStore.AddHistory(statement);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                or JsonException or NotSupportedException)
            {
                ReportLibraryError(ex);
            }

            SetBusy(true, "Executing SQL");
            try
            {
                (DataTable? results, int affected) = await Task.Run(() => ExecuteStatement(statement, kind));
                resultsGrid.DataSource = results;
                statusLabel.Text = kind switch
                {
                    SqlStatementKind.Query => $"Query returned {results!.Rows.Count} row(s)." +
                        (pendingTransaction == null ? "" : " DML changes are still pending."),
                    SqlStatementKind.Dml => $"{affected} row(s) affected. Changes are pending; commit or roll back.",
                    _ => "DDL executed. Oracle committed it implicitly."
                };
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex, "Executing SQL worksheet statement");
                statusLabel.Text = "SQL failed.";
                MessageBox.Show(this, $"Unable to run SQL: {ex.Message}", "SQL Worksheet",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private (DataTable? Results, int Affected) ExecuteStatement(string statement, SqlStatementKind kind)
        {
            if (kind == SqlStatementKind.Query)
            {
                DataTable results = new DataTable();
                if (pendingTransaction != null && transactionConnection != null)
                {
                    using OracleCommand command = new OracleCommand(statement, transactionConnection)
                    {
                        Transaction = pendingTransaction
                    };
                    using OracleDataReader reader = command.ExecuteReader();
                    results.Load(reader);
                }
                else
                {
                    using OracleConnection connection = new OracleConnection(connectionString);
                    connection.Open();
                    using OracleCommand command = new OracleCommand(statement, connection);
                    using OracleDataReader reader = command.ExecuteReader();
                    results.Load(reader);
                }
                return (results, 0);
            }

            if (kind == SqlStatementKind.Dml)
            {
                if (pendingTransaction == null)
                {
                    OracleConnection connection = new OracleConnection(connectionString);
                    try
                    {
                        connection.Open();
                        pendingTransaction = connection.BeginTransaction();
                        transactionConnection = connection;
                    }
                    catch
                    {
                        connection.Dispose();
                        throw;
                    }
                }

                using OracleCommand command = new OracleCommand(statement, transactionConnection)
                {
                    Transaction = pendingTransaction
                };
                return (null, command.ExecuteNonQuery());
            }

            using OracleConnection ddlConnection = new OracleConnection(connectionString);
            ddlConnection.Open();
            using OracleCommand ddlCommand = new OracleCommand(statement, ddlConnection);
            return (null, ddlCommand.ExecuteNonQuery());
        }

        private void ShowSqlLibrary(bool favorites)
        {
            using SqlLibraryForm library = new SqlLibraryForm(favorites);
            if (library.ShowDialog(this) == DialogResult.OK && library.SelectedSql != null)
            {
                if (!string.IsNullOrWhiteSpace(sqlEditor.Text) &&
                    MessageBox.Show(this, "Replace the SQL currently in the editor?", "Load SQL",
                        MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                        MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                sqlEditor.Text = library.SelectedSql;
            }
        }

        private void SaveFavorite()
        {
            string sql = sqlEditor.Text.Trim();
            if (sql.Length == 0)
            {
                MessageBox.Show(this, "Enter SQL before saving a favorite.", "SQL favorites",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try
            {
                LocalDataStore.AddFavorite(sql);
                statusLabel.Text = "SQL saved to favorites.";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                or JsonException or NotSupportedException)
            {
                ReportLibraryError(ex);
            }
        }

        private void ReportLibraryError(Exception ex)
        {
            AppErrorLog.Write(ex, "Accessing SQL history and favorites");
            MessageBox.Show(this, $"Unable to access SQL history and favorites next to the executable: {ex.Message}",
                "SQL library", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private void SetBusy(bool value, string name = "")
        {
            busy = value;
            operationName = name;
            runButton.Enabled = !value;
            sqlEditor.ReadOnly = value;
            historyButton.Enabled = !value;
            favoritesButton.Enabled = !value;
            saveFavoriteButton.Enabled = !value;
            commitButton.Enabled = !value && pendingTransaction != null;
            rollbackButton.Enabled = !value && pendingTransaction != null;
            activity.Visible = value;
            if (value)
            {
                operationTime.Restart();
                UpdateActivityStatus();
                activityTimer.Start();
            }
            else
            {
                activityTimer.Stop();
                operationTime.Stop();
            }
        }

        private void UpdateActivityStatus()
        {
            statusLabel.Text = $"{operationName}... {operationTime.Elapsed:hh\\:mm\\:ss} elapsed (remaining time unknown).";
        }

        private async void CommitButton_Click(object? sender, EventArgs e) =>
            await FinishTransactionAsync(commit: true);

        private async void RollbackButton_Click(object? sender, EventArgs e) =>
            await FinishTransactionAsync(commit: false);

        private async Task<bool> FinishTransactionAsync(bool commit)
        {
            if (busy || pendingTransaction == null) return false;
            OracleTransaction transaction = pendingTransaction;
            OracleConnection? connection = transactionConnection;
            SetBusy(true, commit ? "Committing" : "Rolling back");
            bool success = false;
            try
            {
                await Task.Run(() =>
                {
                    if (commit) transaction.Commit();
                    else transaction.Rollback();
                });
                statusLabel.Text = commit ? "Changes committed." : "Pending changes rolled back.";
                success = true;
            }
            catch (Exception ex)
            {
                string action = commit ? "Commit" : "Rollback";
                AppErrorLog.Write(ex, $"{action} SQL worksheet transaction");
                statusLabel.Text = $"{action} failed; the final database state may be uncertain.";
                MessageBox.Show(this, $"{action} failed; the final database state may be uncertain: {ex.Message}",
                    $"{action} failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                pendingTransaction = null;
                transactionConnection = null;
                try
                {
                    await Task.Run(() =>
                    {
                        try { transaction.Dispose(); }
                        finally { connection?.Dispose(); }
                    });
                }
                catch (Exception ex)
                {
                    AppErrorLog.Write(ex, "Disposing SQL worksheet transaction");
                    statusLabel.Text = "Transaction cleanup failed; the database state may be uncertain.";
                    MessageBox.Show(this, $"Transaction cleanup failed: {ex.Message}",
                        "SQL Worksheet", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    success = false;
                }
                finally
                {
                    SetBusy(false);
                }
            }
            return success;
        }

        private async void SqlWorksheetForm_FormClosing(object? sender, FormClosingEventArgs e)
        {
            if (busy)
            {
                e.Cancel = true;
                MessageBox.Show(this, "Wait for the current database operation to finish.",
                    "SQL Worksheet", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (pendingTransaction == null || closeAfterRollback) return;
            e.Cancel = true;
            if (MessageBox.Show(this,
                "There are uncommitted DML changes. Roll them back before closing?",
                "Uncommitted SQL changes", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes &&
                await FinishTransactionAsync(commit: false))
            {
                closeAfterRollback = true;
                Close();
            }
        }

        private static string NormalizeStatement(string input)
        {
            string statement = input.Trim();
            if (statement.Length == 0)
            {
                throw new InvalidOperationException("Enter a SQL statement first.");
            }

            if (statement.EndsWith(";", StringComparison.Ordinal))
            {
                statement = statement.Substring(0, statement.Length - 1).TrimEnd();
            }

            return statement;
        }

        private static SqlStatementKind ClassifyStatement(string statement)
        {
            string keyword = GetFirstKeyword(statement);
            return keyword switch
            {
                "SELECT" or "WITH" => SqlStatementKind.Query,
                "INSERT" or "UPDATE" or "DELETE" or "MERGE" => SqlStatementKind.Dml,
                "CREATE" or "ALTER" or "DROP" or "TRUNCATE" or "RENAME" or
                "COMMENT" or "GRANT" or "REVOKE" or "ANALYZE" or "FLASHBACK" or "PURGE"
                    => SqlStatementKind.Ddl,
                "COMMIT" or "ROLLBACK" => SqlStatementKind.TransactionControl,
                _ => throw new InvalidOperationException(
                    $"The statement type '{keyword}' is not supported by this worksheet.")
            };
        }

        private static string GetFirstKeyword(string statement)
        {
            int index = 0;
            while (index < statement.Length)
            {
                while (index < statement.Length && char.IsWhiteSpace(statement[index])) index++;

                if (index + 1 < statement.Length && statement[index] == '-' && statement[index + 1] == '-')
                {
                    index += 2;
                    while (index < statement.Length && statement[index] != '\n') index++;
                    continue;
                }

                if (index + 1 < statement.Length && statement[index] == '/' && statement[index + 1] == '*')
                {
                    int endComment = statement.IndexOf("*/", index + 2, StringComparison.Ordinal);
                    if (endComment < 0)
                    {
                        throw new InvalidOperationException("The SQL contains an unclosed block comment.");
                    }

                    index = endComment + 2;
                    continue;
                }

                break;
            }

            int start = index;
            while (index < statement.Length &&
                (char.IsLetter(statement[index]) || statement[index] == '_'))
            {
                index++;
            }

            if (start == index)
            {
                throw new InvalidOperationException("The statement must start with a SQL keyword.");
            }

            return statement.Substring(start, index - start).ToUpperInvariant();
        }

        private enum SqlStatementKind
        {
            Query,
            Dml,
            Ddl,
            TransactionControl
        }
    }
}

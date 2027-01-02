using System;
using System.Collections.Generic;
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
        private readonly WorksheetExecutor? worksheetExecutor;
        private WorksheetExecutor executor => worksheetExecutor ??
            throw new InvalidOperationException("SQL execution is disabled in offline demo mode.");
        private bool isDemoMode => worksheetExecutor == null;
        private readonly SqlEditor sqlEditor;
        private readonly DataGridView resultsGrid;
        private readonly Label statusLabel;
        private readonly Button runButton;
        private readonly Button runAllButton;
        private readonly SqlStatementGutter statementGutter;
        private readonly Button commitButton;
        private readonly Button rollbackButton;
        private readonly Button historyButton;
        private readonly Button favoritesButton;
        private readonly Button saveFavoriteButton;
        private readonly Button loadMoreButton;
        private readonly ProgressBar activity;
        private readonly System.Windows.Forms.Timer activityTimer = new System.Windows.Forms.Timer();
        private readonly Stopwatch operationTime = new Stopwatch();
        private string operationName = "";
        private bool busy;
        private bool closeAfterRollback;

        public SqlWorksheetForm(string connectionString)
            : this(new WorksheetExecutor(connectionString), null)
        {
        }

        internal SqlWorksheetForm(string connectionString, string connectionIdentity)
            : this(new WorksheetExecutor(connectionString), connectionIdentity)
        {
        }

        internal static SqlWorksheetForm CreateDemo() =>
            new SqlWorksheetForm(executor: null, "OFFLINE DEMO - fictional data");

        private SqlWorksheetForm(WorksheetExecutor? executor, string? connectionIdentity)
        {
            worksheetExecutor = executor;
            Text = isDemoMode ? "SQL Worksheet - OFFLINE DEMO" : "SQL Worksheet";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1050, 720);
            MinimumSize = new Size(750, 520);
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;

            sqlEditor = new SqlEditor
            {
                Dock = DockStyle.Fill,
                Font = new Font("Consolas", 10F),
            };
            Label editorLabel = new Label
            {
                Dock = DockStyle.Top,
                Height = 22,
                Text = "Separate statements with semicolons. Use a play button or Ctrl+Enter to run one."
            };
            Panel editorPanel = new Panel { Dock = DockStyle.Fill };
            statementGutter = new SqlStatementGutter(sqlEditor);
            editorPanel.Controls.Add(sqlEditor);
            editorPanel.Controls.Add(statementGutter);
            editorPanel.Controls.Add(editorLabel);

            runButton = new Button
            {
                AutoSize = true,
                Text = "Run current",
                UseVisualStyleBackColor = true
            };
            runAllButton = new Button
            {
                AutoSize = true,
                Text = "Run all",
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
                Dock = DockStyle.Top,
                Height = 42,
                FlowDirection = FlowDirection.LeftToRight,
                Padding = new Padding(4),
                WrapContents = false
            };
            commands.Controls.Add(runButton);
            commands.Controls.Add(runAllButton);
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
            loadMoreButton = new Button
            {
                Dock = DockStyle.Right,
                Enabled = false,
                Text = "Load more rows",
                Width = 120
            };
            Panel resultStatus = new Panel { Dock = DockStyle.Fill };
            resultStatus.Controls.Add(statusLabel);
            resultStatus.Controls.Add(loadMoreButton);

            TableLayoutPanel layout = new TableLayoutPanel
            {
                ColumnCount = 1,
                Dock = DockStyle.Fill,
                RowCount = 2
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            SplitContainer editorSplit = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                Size = new Size(1050, 690),
                Panel1MinSize = 80,
                Panel2MinSize = 100,
                SplitterWidth = 6,
                SplitterDistance = 190
            };
            editorSplit.Panel1.Controls.Add(editorPanel);
            editorSplit.Panel2.Controls.Add(resultsGrid);
            editorSplit.Panel2.Controls.Add(commands);
            layout.Controls.Add(editorSplit, 0, 0);
            layout.Controls.Add(resultStatus, 0, 1);
            Controls.Add(layout);
            if (connectionIdentity != null)
            {
                Label connectionLabel = new Label
                {
                    AutoEllipsis = true,
                    Dock = DockStyle.Top,
                    Height = 24,
                    Padding = new Padding(6, 0, 0, 0),
                    Text = $"Connection: {connectionIdentity}",
                    TextAlign = ContentAlignment.MiddleLeft
                };
                Controls.Add(connectionLabel);
            }

            runButton.Click += RunButton_Click;
            runAllButton.Click += async (_, _) => await RunStatementsAsync(SqlStatementParser.Split(sqlEditor.Text));
            statementGutter.RunStatement += async statement =>
                await RunStatementsAsync(new[] { statement });
            commitButton.Click += CommitButton_Click;
            rollbackButton.Click += RollbackButton_Click;
            historyButton.Click += (_, _) => ShowSqlLibrary(false);
            favoritesButton.Click += (_, _) => ShowSqlLibrary(true);
            saveFavoriteButton.Click += (_, _) => SaveFavorite();
            loadMoreButton.Click += async (_, _) => await LoadMoreResultsAsync();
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
            if (isDemoMode)
            {
                editorLabel.Text = "Offline demo: example SQL and results (execution unavailable)";
                sqlEditor.Text = "SELECT ORDER_ID, CUSTOMER_ID, ORDER_DATE, STATUS, TOTAL_AMOUNT" +
                    Environment.NewLine + "FROM ORDERS" + Environment.NewLine +
                    "ORDER BY ORDER_DATE DESC";
                sqlEditor.ReadOnly = true;
                runButton.Enabled = false;
                runAllButton.Enabled = false;
                statementGutter.Enabled = false;
                historyButton.Enabled = false;
                favoritesButton.Enabled = false;
                saveFavoriteButton.Enabled = false;
                DataTable results = DemoData.CreateTable("ORDERS");
                results.DefaultView.Sort = "ORDER_DATE DESC";
                resultsGrid.DataSource = results;
                statusLabel.Text = "OFFLINE DEMO - fictional results; SQL execution is unavailable.";
            }
        }

        private async void RunButton_Click(object? sender, EventArgs e)
        {
            List<SqlStatementSpan> statements = SqlStatementParser.Split(sqlEditor.Text);
            if (statements.Count == 0)
            {
                await RunStatementsAsync(statements);
                return;
            }
            int position = sqlEditor.SelectionStart;
            SqlStatementSpan selected = statements[statements.Count - 1];
            foreach (SqlStatementSpan statement in statements)
            {
                if (position < statement.End)
                {
                    selected = statement;
                    break;
                }
            }
            await RunStatementsAsync(new[] { selected });
        }

        private async Task RunStatementsAsync(IReadOnlyList<SqlStatementSpan> statements)
        {
            if (isDemoMode || busy) return;
            if (statements.Count == 0)
            {
                MessageBox.Show(this, "Enter a SQL statement first.", "SQL Worksheet",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            int completed = 0;
            SetBusy(true, "Executing SQL");
            try
            {
                foreach (SqlStatementSpan span in statements)
                {
                    string statement = SqlStatementParser.Normalize(span.Text);
                    SqlStatementKind kind = SqlStatementParser.Classify(statement);
                    if (kind == SqlStatementKind.TransactionControl)
                        throw new InvalidOperationException(
                            "Use the worksheet's Commit and Rollback buttons for transaction control.");
                    if (kind == SqlStatementKind.Ddl && executor.PendingTransaction != null)
                        throw new InvalidOperationException(
                            "Resolve pending DML with Commit or Rollback before running DDL. Oracle commits DDL implicitly.");
                    if (kind == SqlStatementKind.Ddl && MessageBox.Show(this,
                        "Oracle commits DDL implicitly. This statement cannot be undone with Rollback. Continue?",
                        "Execute DDL", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    {
                        statusLabel.Text = $"Run stopped after {completed} statement(s).";
                        return;
                    }

                    try
                    {
                        LocalDataStore.AddHistory(statement);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException
                        or JsonException or NotSupportedException)
                    {
                        ReportLibraryError(ex);
                    }

                    (DataTable? results, int affected) = await Task.Run(() =>
                        executor.ExecuteStatement(statement, kind));
                    completed++;
                    resultsGrid.DataSource = results;
                    string result = kind switch
                    {
                        SqlStatementKind.Query => $"Loaded {results!.Rows.Count} row(s)." +
                            (executor.HasMoreResultRows ? " More rows are available." : "") +
                            (executor.PendingTransaction == null ? "" : " DML changes are still pending."),
                        SqlStatementKind.Dml => $"{affected} row(s) affected. Changes are pending; commit or roll back.",
                        _ => "DDL executed. Oracle committed it implicitly."
                    };
                    statusLabel.Text = statements.Count > 1
                        ? $"{completed}/{statements.Count} statements executed. {result}"
                        : result;
                }
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex, "Executing SQL worksheet statement");
                MessageBox.Show(this, $"Unable to run statement {completed + 1}; " +
                    $"{completed} statement(s) completed. {ex.Message}", "SQL Worksheet",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                statusLabel.Text = $"SQL failed after {completed} statement(s).";
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task LoadMoreResultsAsync()
        {
            if (isDemoMode || busy || !executor.HasMoreResultRows) return;
            SetBusy(true, "Loading more rows");
            try
            {
                if (resultsGrid.DataSource is not DataTable results)
                    throw new InvalidOperationException("The worksheet result table is unavailable.");
                using DataTable page = await Task.Run(executor.ReadNextResults);
                WorksheetResultReader.AppendPage(results, page);
                statusLabel.Text = $"Loaded {results.Rows.Count} row(s)." +
                    (executor.HasMoreResultRows ? " More rows are available." : "") +
                    (executor.PendingTransaction == null ? "" : " DML changes are still pending.");
            }
            catch (Exception ex)
            {
                try
                {
                    await Task.Run(executor.CloseResults);
                }
                catch (Exception closeException)
                {
                    ex = new AggregateException("Loading and closing SQL results failed.", ex, closeException);
                }
                AppErrorLog.Write(ex, "Loading additional SQL worksheet rows");
                statusLabel.Text = "Unable to load additional rows; rerun the query to retry.";
                MessageBox.Show(this, $"Unable to load additional rows: {ex.Message}" +
                    Environment.NewLine + "Rerun the query to retry.", "SQL Worksheet",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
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
            runAllButton.Enabled = !value;
            statementGutter.Enabled = !value;
            sqlEditor.ReadOnly = value;
            historyButton.Enabled = !value;
            favoritesButton.Enabled = !value;
            saveFavoriteButton.Enabled = !value;
            loadMoreButton.Enabled = !value && executor.HasMoreResultRows;
            commitButton.Enabled = !value && executor.PendingTransaction != null;
            rollbackButton.Enabled = !value && executor.PendingTransaction != null;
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
            if (busy || executor.PendingTransaction == null) return false;
            OracleTransaction transaction = executor.PendingTransaction;
            OracleConnection? connection = executor.TransactionConnection;
            SetBusy(true, commit ? "Committing" : "Rolling back");
            bool success = false;
            try
            {
                await Task.Run(() =>
                {
                    executor.CloseResults();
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
                executor.ClearTransaction();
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
            if (isDemoMode) return;
            if (busy)
            {
                e.Cancel = true;
                MessageBox.Show(this, "Wait for the current database operation to finish.",
                    "SQL Worksheet", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (executor.PendingTransaction == null || closeAfterRollback)
            {
                try
                {
                    executor.CloseResults();
                }
                catch (Exception ex)
                {
                    AppErrorLog.Write(ex, "Closing SQL worksheet results");
                    MessageBox.Show(this, $"Unable to close SQL results: {ex.Message}",
                        "SQL Worksheet", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    e.Cancel = true;
                }
                return;
            }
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

    }
}

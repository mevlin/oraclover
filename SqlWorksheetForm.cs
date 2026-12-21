using System;
using System.Data;
using System.Drawing;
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
            FormClosing += SqlWorksheetForm_FormClosing;
        }

        private void RunButton_Click(object? sender, EventArgs e)
        {
            try
            {
                string statement = NormalizeStatement(sqlEditor.Text);
                switch (ClassifyStatement(statement))
                {
                    case SqlStatementKind.Query:
                        RunQuery(statement);
                        break;
                    case SqlStatementKind.Dml:
                        RunDml(statement);
                        break;
                    case SqlStatementKind.Ddl:
                        RunDdl(statement);
                        break;
                    default:
                        throw new InvalidOperationException(
                            "Use the worksheet's Commit and Rollback buttons for transaction control. " +
                            "This worksheet accepts SELECT/WITH queries, DML, and DDL statements.");
                }
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex, "Executing SQL worksheet statement");
                statusLabel.Text = "SQL failed.";
                MessageBox.Show($"Unable to run SQL: {ex.Message}", "SQL Worksheet",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void RunQuery(string statement)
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

            resultsGrid.DataSource = results;
            statusLabel.Text = pendingTransaction == null
                ? $"Query returned {results.Rows.Count} row(s)."
                : $"Query returned {results.Rows.Count} row(s). DML changes are still pending.";
        }

        private void RunDml(string statement)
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
            int rowsAffected = command.ExecuteNonQuery();
            resultsGrid.DataSource = null;
            commitButton.Enabled = true;
            rollbackButton.Enabled = true;
            statusLabel.Text = $"{rowsAffected} row(s) affected. Changes are pending; commit or roll back.";
        }

        private void RunDdl(string statement)
        {
            if (pendingTransaction != null)
            {
                throw new InvalidOperationException(
                    "Resolve pending DML with Commit or Rollback before running DDL. " +
                    "Oracle commits DDL implicitly.");
            }

            DialogResult result = MessageBox.Show(
                "Oracle commits DDL implicitly. This statement cannot be undone with Rollback. Continue?",
                "Execute DDL",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes) return;

            using OracleConnection connection = new OracleConnection(connectionString);
            connection.Open();
            using OracleCommand command = new OracleCommand(statement, connection);
            command.ExecuteNonQuery();
            resultsGrid.DataSource = null;
            statusLabel.Text = "DDL executed. Oracle committed it implicitly.";
        }

        private void CommitButton_Click(object? sender, EventArgs e)
        {
            if (pendingTransaction == null)
            {
                statusLabel.Text = "There are no pending changes to commit.";
                return;
            }

            try
            {
                pendingTransaction.Commit();
                statusLabel.Text = "Changes committed.";
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex, "Committing SQL worksheet transaction");
                statusLabel.Text = "Commit failed; the final database state may be uncertain.";
                MessageBox.Show(
                    $"Commit failed. The final database state may be uncertain: {ex.Message}",
                    "Commit failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                EndTransaction();
            }
        }

        private void RollbackButton_Click(object? sender, EventArgs e)
        {
            RollbackPendingTransaction();
        }

        private bool RollbackPendingTransaction()
        {
            if (pendingTransaction == null)
            {
                statusLabel.Text = "There are no pending changes to roll back.";
                return true;
            }

            try
            {
                pendingTransaction.Rollback();
                statusLabel.Text = "Pending changes rolled back.";
                return true;
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex, "Rolling back SQL worksheet transaction");
                statusLabel.Text = "Rollback failed.";
                MessageBox.Show($"Rollback failed: {ex.Message}", "Rollback failed",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
            finally
            {
                EndTransaction();
            }
        }

        private void EndTransaction()
        {
            OracleTransaction? transaction = pendingTransaction;
            OracleConnection? connection = transactionConnection;
            pendingTransaction = null;
            transactionConnection = null;
            commitButton.Enabled = false;
            rollbackButton.Enabled = false;

            transaction?.Dispose();
            connection?.Dispose();
        }

        private void SqlWorksheetForm_FormClosing(object? sender, FormClosingEventArgs e)
        {
            if (pendingTransaction == null) return;

            DialogResult result = MessageBox.Show(
                "There are uncommitted DML changes. Roll them back before closing?",
                "Uncommitted SQL changes",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes || !RollbackPendingTransaction())
            {
                e.Cancel = true;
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

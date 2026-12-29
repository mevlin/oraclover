using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover
{
    public partial class DatabaseBrowserForm
    {
        private void InitializeDiagnosticsMenu()
        {
            MenuStrip menuStrip = new MenuStrip();
            ToolStripMenuItem viewMenu = new ToolStripMenuItem("View");
            ToolStripMenuItem monospaceGridItem =
                new ToolStripMenuItem("Monospace data grid")
                {
                    CheckOnClick = true,
                    Checked = monospaceGridEnabled
                };
            ToolStripMenuItem diagnosticsMenu = new ToolStripMenuItem("Diagnostics");
            ToolStripMenuItem sqlWorksheetItem = new ToolStripMenuItem("SQL Worksheet...");
            ToolStripMenuItem invalidObjectsMenu = new ToolStripMenuItem("Invalid Objects");
            ToolStripMenuItem viewInvalidObjectsItem =
                new ToolStripMenuItem("View invalid objects");
            ToolStripMenuItem recompileInvalidObjectsItem =
                new ToolStripMenuItem("Recompile invalid objects...");
            ToolStripMenuItem databaseLocksItem = new ToolStripMenuItem("Blocking Sessions");
            ToolStripMenuItem sessionsItem = new ToolStripMenuItem("Current User Sessions");
            ToolStripMenuItem copyLoadTimingReportItem =
                new ToolStripMenuItem("Copy Load Timing Report");
            ToolStripMenuItem openErrorLogItem = new ToolStripMenuItem("Open Error Log");
            ToolStripMenuItem objectsMenu = new ToolStripMenuItem("Objects");
            ToolStripMenuItem browseObjectsItem =
                new ToolStripMenuItem("Browse User Objects (read-only)...");
            ToolStripMenuItem windowMenu = new ToolStripMenuItem("Window");
            ToolStripMenuItem newBrowserWindowItem =
                new ToolStripMenuItem("New Browser Window");
            ToolStripButton themeButton = new ToolStripButton("Theme editor...")
            {
                Alignment = ToolStripItemAlignment.Right,
                Visible = ThemeManager.ThemeEditorEnabled
            };
            ToolStripButton disconnectButton = new ToolStripButton("Disconnect")
            {
                Alignment = ToolStripItemAlignment.Right
            };
            if (isDemoMode)
            {
                recompileInvalidObjectsItem.Enabled = false;
            }

            monospaceGridItem.CheckedChanged += (_, _) =>
                SetGridMonospace(monospaceGridItem.Checked);
            viewMenu.DropDownItems.Add(monospaceGridItem);
            sqlWorksheetItem.Click += (_, _) =>
            {
                SqlWorksheetForm worksheet = isDemoMode
                    ? SqlWorksheetForm.CreateDemo()
                    : new SqlWorksheetForm(connectionString, connectionIdentity);
                worksheet.Icon = Icon;
                openWorksheets.Add(worksheet);
                worksheet.FormClosed += (_, _) => openWorksheets.Remove(worksheet);
                ThemeManager.Apply(worksheet, ThemeManager.CurrentProfile);
                worksheet.Show();
            };
            themeButton.Click += (_, _) =>
            {
                using ThemeEditorForm editor =
                    new ThemeEditorForm(ThemeManager.CurrentProfile);
                editor.ShowDialog(this);
            };
            disconnectButton.Click += (_, _) => disconnectFromDatabase();
            newBrowserWindowItem.Click += (_, _) => openBrowserWindow();
            browseObjectsItem.Click += (_, _) =>
            {
                DatabaseObjectsForm browser = isDemoMode
                    ? DatabaseObjectsForm.CreateDemo(Icon)
                    : new DatabaseObjectsForm(connectionString, Icon, connectionIdentity);
                openObjectBrowsers.Add(browser);
                browser.FormClosed += (_, _) => openObjectBrowsers.Remove(browser);
                browser.Show(this);
            };
            viewInvalidObjectsItem.Click += (_, _) => ShowInvalidObjects();
            recompileInvalidObjectsItem.Click += async (_, _) =>
                await RecompileInvalidObjectsAsync(recompileInvalidObjectsItem);
            databaseLocksItem.Click += (_, _) => ShowDiagnostic(
                "Blocking Sessions", BlockingSessionsService.Query, blockingSessions: true);
            sessionsItem.Click += (_, _) => ShowDiagnostic(
                "Current User Sessions", BlockingSessionsService.CurrentUserSessionsQuery, currentUserSessions: true);
            copyLoadTimingReportItem.Click += (_, _) => CopyLoadTimingReport();
            openErrorLogItem.Click += (_, _) =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = AppErrorLog.LogFilePath,
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    AppErrorLog.Write(ex, "Opening the error log");
                    MessageBox.Show(
                        this,
                        $"Unable to open the error log. Its path is:{Environment.NewLine}" +
                            AppErrorLog.LogFilePath + Environment.NewLine + Environment.NewLine +
                            ex.Message,
                        "Error Log",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            };

            diagnosticsMenu.DropDownItems.Add(sqlWorksheetItem);
            diagnosticsMenu.DropDownItems.Add(new ToolStripSeparator());
            invalidObjectsMenu.DropDownItems.Add(viewInvalidObjectsItem);
            invalidObjectsMenu.DropDownItems.Add(recompileInvalidObjectsItem);
            diagnosticsMenu.DropDownItems.Add(invalidObjectsMenu);
            diagnosticsMenu.DropDownItems.Add(databaseLocksItem);
            diagnosticsMenu.DropDownItems.Add(sessionsItem);
            diagnosticsMenu.DropDownItems.Add(new ToolStripSeparator());
            diagnosticsMenu.DropDownItems.Add(copyLoadTimingReportItem);
            diagnosticsMenu.DropDownItems.Add(openErrorLogItem);
            objectsMenu.DropDownItems.Add(browseObjectsItem);
            windowMenu.DropDownItems.Add(newBrowserWindowItem);
            menuStrip.Items.Add(windowMenu);
            menuStrip.Items.Add(objectsMenu);
            menuStrip.Items.Add(viewMenu);
            menuStrip.Items.Add(diagnosticsMenu);
            menuStrip.Items.Add(themeButton);
            menuStrip.Items.Add(disconnectButton);
            menuStrip.Dock = DockStyle.Top;
            menuStrip.Name = "menuDiagnostics";
            MainMenuStrip = menuStrip;
            Controls.Add(menuStrip);
            Controls.SetChildIndex(menuStrip, 0);
        }

        private T MeasureLoad<T>(
            string area,
            string operation,
            Func<T> action,
            Func<T, string>? getDetails = null)
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            string details = "";
            try
            {
                T result = action();
                details = getDetails?.Invoke(result) ?? "";
                return result;
            }
            finally
            {
                stopwatch.Stop();
                RecordLoadTiming(area, operation, stopwatch.Elapsed, details);
            }
        }

        private void RecordLoadTiming(
            string area,
            string operation,
            TimeSpan elapsed,
            string details = "")
        {
            LoadTiming timing = new LoadTiming(
                DateTimeOffset.Now,
                area,
                operation,
                (long)elapsed.TotalMilliseconds,
                details);
            lock (loadTimingsLock)
            {
                loadTimings.Add(timing);
                if (loadTimings.Count > 300)
                {
                    loadTimings.RemoveRange(0, loadTimings.Count - 300);
                }
            }
        }

        private void CopyLoadTimingReport()
        {
            List<LoadTiming> timings;
            lock (loadTimingsLock)
            {
                timings = new List<LoadTiming>(loadTimings);
            }
            timings.Sort((left, right) =>
                right.ElapsedMilliseconds.CompareTo(left.ElapsedMilliseconds));

            StringBuilder report = new StringBuilder();
            Version? appVersion = Assembly.GetExecutingAssembly().GetName().Version;
            report.AppendLine("Oraclover load timing report");
            report.AppendLine($"Captured: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
            report.AppendLine($"Application version: {appVersion?.ToString() ?? "unknown"}");
            report.AppendLine($"Current table: {currentTableName ?? "(none)"}");
            report.AppendLine(
                "Timings are milliseconds; end-to-end table loads include UI binding.");
            report.AppendLine("No connection strings, credentials, SQL text, or filters are included.");
            report.AppendLine();

            if (cellFormattingCount > 0)
            {
                double formatMilliseconds =
                    cellFormattingElapsedTicks * 1000.0 / Stopwatch.Frequency;
                report.AppendLine(
                    $"Grid cell formatting since table load " +
                    $"({cellFormattingTableName ?? "unknown"}): " +
                    $"{cellFormattingCount:N0} calls, {formatMilliseconds:0.###} ms total.");
                report.AppendLine();
            }

            if (timings.Count == 0)
            {
                report.AppendLine(
                    "No load timings captured yet. Select a table and visit its metadata tabs first.");
            }
            else
            {
                report.AppendLine("Recorded operations (slowest first):");
                foreach (LoadTiming timing in timings)
                {
                    report.Append($"{timing.ElapsedMilliseconds,7} ms  ");
                    report.Append($"{timing.Area} / {timing.Operation}  ");
                    report.Append($"{timing.Timestamp:HH:mm:ss}");
                    if (timing.Details.Length > 0)
                    {
                        report.Append($"  [{timing.Details}]");
                    }
                    report.AppendLine();
                }
            }

            try
            {
                Clipboard.SetText(report.ToString());
                MessageBox.Show(
                    this,
                    "The load timing report was copied. Paste it into your reply so I can inspect it.",
                    "Load timing report",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex, "Copying the load timing report");
                MessageBox.Show(
                    this,
                    $"Unable to copy the load timing report: {ex.Message}",
                    "Load timing report",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private async Task RecompileInvalidObjectsAsync(
            ToolStripMenuItem recompileMenuItem)
        {
            if (MessageBox.Show(
                    this,
                    "Attempt to recompile all invalid objects owned by the connected user? " +
                    "Oracle DDL commits implicitly and recompilation can affect dependent objects. " +
                    "Objects that still have compilation errors will remain invalid.",
                    "Recompile invalid objects",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }

            recompileMenuItem.Enabled = false;
            UseWaitCursor = true;
            try
            {
                int remainingInvalidObjects = await Task.Run(() =>
                    InvalidObjectsService.RecompileAll(connectionString));

                MessageBox.Show(
                    this,
                    remainingInvalidObjects == 0
                        ? "Recompilation completed. No invalid objects remain."
                        : $"Recompilation completed. {remainingInvalidObjects:N0} " +
                            "invalid object(s) remain; review their compilation errors.",
                    "Recompilation complete",
                    MessageBoxButtons.OK,
                    remainingInvalidObjects == 0
                        ? MessageBoxIcon.Information
                        : MessageBoxIcon.Warning);
                ShowInvalidObjects();
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex, "Recompiling invalid objects");
                MessageBox.Show(
                    this,
                    $"Unable to recompile invalid objects: {ex.Message}" +
                        $"{Environment.NewLine}{Environment.NewLine}" +
                        $"Diagnostic details: {AppErrorLog.LogFilePath}",
                    "Recompilation failed",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                if (!IsDisposed && !Disposing)
                {
                    recompileMenuItem.Enabled = true;
                    UseWaitCursor = false;
                }
            }
        }

        private void ShowInvalidObjects()
        {
            InvalidObjectsForm window = new InvalidObjectsForm(
                isDemoMode ? null : connectionString, connectionIdentity, Icon);
            window.Show(this);
        }

        private Label CreateConnectionLabel() => new Label
        {
            Dock = DockStyle.Top,
            Height = 26,
            Padding = new Padding(8, 0, 0, 0),
            AutoEllipsis = true,
            Text = $"Connection: {connectionIdentity}",
            TextAlign = ContentAlignment.MiddleLeft
        };

        private async void ShowDiagnostic(string title, string query, bool blockingSessions = false,
            bool currentUserSessions = false)
        {
            Form resultsWindow = new Form
            {
                Text = isDemoMode ? $"{title} - OFFLINE DEMO" : title,
                StartPosition = FormStartPosition.CenterParent,
                Size = new Size(1100, 650),
                MinimumSize = new Size(700, 400),
                Icon = Icon
            };
            Label status = new Label
            {
                Dock = DockStyle.Top,
                Height = 30,
                Padding = new Padding(8, 0, 0, 0),
                TextAlign = ContentAlignment.MiddleLeft
            };
            ProgressBar progress = new ProgressBar
            {
                Dock = DockStyle.Top,
                Style = ProgressBarStyle.Marquee,
                Height = 8
            };
            DataGridView resultsGrid = new DataGridView
            {
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
                Dock = DockStyle.Fill,
                ReadOnly = true,
                MultiSelect = currentUserSessions,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect
            };
            Button refreshButton = new Button { Text = "Refresh", AutoSize = true };
            Button killButton = new Button
            {
                Text = currentUserSessions ? "Kill selected sessions..." : "Kill blocking session...",
                AutoSize = true,
                Enabled = false
            };
            TextBox sqlText = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false
            };
            bool busy = false;
            OracleSessionIdentity? SelectedSession()
            {
                if (resultsGrid.CurrentRow?.DataBoundItem is not DataRowView row) return null;
                return OracleSessionIdentity.TryCreate(
                    row["BLOCKING_INSTANCE"], row["BLOCKING_SID"], row["BLOCKING_SERIAL"],
                    out OracleSessionIdentity session) ? session : null;
            }
            void UpdateSelection()
            {
                if (currentUserSessions)
                {
                    killButton.Enabled = !busy && !isDemoMode &&
                        TryGetSelectedUserSessions(resultsGrid, out _);
                    return;
                }
                if (!blockingSessions) return;
                if (resultsGrid.CurrentRow?.DataBoundItem is DataRowView row)
                {
                    string source = Convert.ToString(row["BLOCKING_SQL_SOURCE"]) ?? "";
                    string text = Convert.ToString(row["BLOCKING_SQL"]) ?? "";
                    sqlText.Text = text.Length == 0
                        ? "SQL text is unavailable (it may no longer be in Oracle's shared SQL area)."
                        : $"{source} SQL (not necessarily the statement that acquired the lock):" +
                            Environment.NewLine + text;
                }
                else sqlText.Clear();
                killButton.Enabled = !busy && !isDemoMode && SelectedSession().HasValue;
            }
            resultsWindow.Controls.Add(resultsGrid);
            if (blockingSessions || currentUserSessions)
            {
                FlowLayoutPanel commands = new FlowLayoutPanel
                {
                    Dock = DockStyle.Top,
                    AutoSize = true
                };
                commands.Controls.Add(refreshButton);
                commands.Controls.Add(killButton);
                if (currentUserSessions)
                    commands.Controls.Add(new Label
                    {
                        AutoSize = true,
                        Margin = new Padding(8, 8, 3, 0),
                        Text = "Use Ctrl or Shift to select multiple sessions."
                    });
                if (blockingSessions)
                {
                    Panel details = new Panel { Dock = DockStyle.Bottom, Height = 150, Padding = new Padding(4) };
                    details.Controls.Add(sqlText);
                    resultsWindow.Controls.Add(details);
                }
                resultsWindow.Controls.Add(commands);
                resultsGrid.SelectionChanged += (_, _) => UpdateSelection();
            }
            resultsWindow.Controls.Add(progress);
            resultsWindow.Controls.Add(status);
            resultsWindow.Controls.Add(CreateConnectionLabel());
            ThemeManager.Apply(resultsWindow, ThemeManager.CurrentProfile);
            async Task LoadResultsAsync()
            {
                busy = true;
                refreshButton.Enabled = false;
                killButton.Enabled = false;
                progress.Visible = true;
                resultsGrid.DataSource = null;
                Stopwatch elapsed = Stopwatch.StartNew();
                using System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 250 };
                void UpdateStatus() =>
                    status.Text = $"Loading... {elapsed.Elapsed:hh\\:mm\\:ss} elapsed (remaining time unknown).";
                timer.Tick += (_, _) =>
                {
                    if (resultsWindow.IsDisposed) timer.Stop();
                    else UpdateStatus();
                };
                UpdateStatus();
                timer.Start();
                try
                {
                    DataTable results = isDemoMode ? DemoData.CreateDiagnostic(title) : await Task.Run(() =>
                    {
                        DataTable table = new DataTable();
                        using OracleConnection connection = new OracleConnection(connectionString);
                        connection.Open();
                        using OracleCommand command = new OracleCommand(query, connection);
                        using OracleDataReader reader = command.ExecuteReader();
                        table.Load(reader);
                        return table;
                    });
                    if (resultsWindow.IsDisposed) return;
                    resultsGrid.DataSource = results;
                    if (blockingSessions)
                        (resultsGrid.Columns["BLOCKING_SQL"] ??
                            throw new InvalidOperationException("The blocking SQL column is missing.")).Visible = false;
                    status.Text = isDemoMode
                        ? $"OFFLINE DEMO - {results.Rows.Count:N0} fictional row(s)."
                        : $"{results.Rows.Count:N0} row(s) returned in {elapsed.Elapsed:hh\\:mm\\:ss}.";
                }
                catch (Exception ex)
                {
                    AppErrorLog.Write(ex, $"Loading diagnostic: {title}");
                    if (!resultsWindow.IsDisposed)
                    {
                        status.Text = "Unable to load results.";
                        MessageBox.Show(resultsWindow, $"Unable to load {title}: {ex.Message}", title,
                            MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
                finally
                {
                    if (!resultsWindow.IsDisposed)
                    {
                        busy = false;
                        refreshButton.Enabled = true;
                        progress.Visible = false;
                        UpdateSelection();
                    }
                }
            }
            refreshButton.Click += async (_, _) => await LoadResultsAsync();
            killButton.Click += async (_, _) =>
            {
                if (currentUserSessions)
                {
                    if (busy || isDemoMode || !TryGetSelectedUserSessions(resultsGrid, out var sessions)) return;
                    StringBuilder list = new StringBuilder();
                    foreach (OracleSessionIdentity item in sessions)
                        list.AppendLine($"SID {item.Sid}, serial {item.Serial}, instance {item.Instance}");
                    if (!ShowSessionDetails(resultsWindow, "Kill selected sessions",
                        $"Kill these {sessions.Count} session(s)? This disconnects clients and rolls back " +
                        "uncommitted work, which may take time. Sessions belonging to Oraclover itself " +
                        "may be included.", list.ToString(), confirm: true)) return;

                    busy = true;
                    refreshButton.Enabled = false;
                    killButton.Enabled = false;
                    resultsGrid.Enabled = false;
                    StringBuilder outcomes = new StringBuilder();
                    string activeConnection = connectionString;
                    try
                    {
                        foreach (OracleSessionIdentity item in sessions)
                        {
                            if (resultsWindow.IsDisposed) return;
                            status.Text = $"Requesting kill for SID {item.Sid}, serial {item.Serial}, instance {item.Instance}...";
                            string outcome;
                            try
                            {
                                await Task.Run(() => BlockingSessionsService.KillCurrentUserSession(activeConnection, item));
                                outcome = "Kill request accepted; cleanup may still be in progress.";
                            }
                            catch (OracleException ex) when (ex.Number == 31)
                            {
                                outcome = "Marked for kill; cleanup may still be in progress.";
                            }
                            catch (Exception ex)
                            {
                                AppErrorLog.Write(ex, "Killing current user session");
                                outcome = $"Failed: {ex.Message}";
                            }
                            outcomes.AppendLine($"SID {item.Sid}, serial {item.Serial}, instance {item.Instance}: {outcome}");
                        }
                        if (resultsWindow.IsDisposed) return;
                        ShowSessionDetails(resultsWindow, "Session kill results",
                            "Oracle reported the following results:", outcomes.ToString(), confirm: false);
                        await LoadResultsAsync();
                    }
                    finally
                    {
                        if (!resultsWindow.IsDisposed)
                        {
                            busy = false;
                            refreshButton.Enabled = true;
                            resultsGrid.Enabled = true;
                            UpdateSelection();
                        }
                    }
                    return;
                }
                OracleSessionIdentity? selected = SelectedSession();
                if (busy || isDemoMode || !selected.HasValue) return;
                OracleSessionIdentity session = selected.Value;
                string username = Convert.ToString(resultsGrid.CurrentRow!.Cells["BLOCKING_USER"].Value) ?? "";
                if (MessageBox.Show(resultsWindow,
                    $"Kill blocking session {session.Sid}, serial {session.Serial}, instance {session.Instance}" +
                    $" (user: {username})?{Environment.NewLine}{Environment.NewLine}" +
                    "This disconnects the session and rolls back its uncommitted work. " +
                    "Rollback and lock release may take time.",
                    "Kill blocking session", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;

                busy = true;
                refreshButton.Enabled = false;
                killButton.Enabled = false;
                try
                {
                    await Task.Run(() => BlockingSessionsService.Kill(connectionString, session));
                    if (resultsWindow.IsDisposed) return;
                    MessageBox.Show(resultsWindow, "Oracle accepted the kill request. Rollback may still be in progress.",
                        "Kill blocking session", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    await LoadResultsAsync();
                }
                catch (OracleException ex) when (ex.Number == 31)
                {
                    if (resultsWindow.IsDisposed) return;
                    MessageBox.Show(resultsWindow, "Oracle marked the session for kill; cleanup may still be in progress.",
                        "Kill blocking session", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    await LoadResultsAsync();
                }
                catch (Exception ex)
                {
                    AppErrorLog.Write(ex, "Killing blocking session");
                    if (!resultsWindow.IsDisposed)
                        MessageBox.Show(resultsWindow, $"Unable to kill the blocking session: {ex.Message}",
                            "Kill blocking session", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally
                {
                    if (!resultsWindow.IsDisposed)
                    {
                        busy = false;
                        refreshButton.Enabled = true;
                        UpdateSelection();
                    }
                }
            };
            resultsWindow.Show(this);
            await LoadResultsAsync();
        }

        internal static bool TryGetSelectedUserSessions(DataGridView grid, out List<OracleSessionIdentity> sessions)
        {
            sessions = new List<OracleSessionIdentity>();
            HashSet<OracleSessionIdentity> unique = new HashSet<OracleSessionIdentity>();
            foreach (DataGridViewRow gridRow in grid.SelectedRows)
            {
                if (gridRow.DataBoundItem is not DataRowView row ||
                    !OracleSessionIdentity.TryCreate(row["INSTANCE_ID"], row["SID"], row["SERIAL#"],
                        out OracleSessionIdentity session))
                    return false;
                if (unique.Add(session)) sessions.Add(session);
            }
            return sessions.Count > 0;
        }

        private static bool ShowSessionDetails(Form owner, string title, string description, string details, bool confirm)
        {
            using Form dialog = new Form
            {
                Text = title,
                StartPosition = FormStartPosition.CenterParent,
                Size = new Size(620, 420),
                MinimumSize = new Size(500, 300),
                MaximizeBox = false,
                MinimizeBox = false
            };
            Label message = new Label
            {
                Dock = DockStyle.Top,
                Height = 72,
                Padding = new Padding(8),
                Text = description
            };
            TextBox text = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Text = details
            };
            FlowLayoutPanel buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 42,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(4)
            };
            Button cancel = new Button
            {
                Text = confirm ? "Cancel" : "Close",
                AutoSize = true,
                DialogResult = DialogResult.Cancel
            };
            buttons.Controls.Add(cancel);
            if (confirm)
                buttons.Controls.Add(new Button { Text = "Kill sessions", AutoSize = true, DialogResult = DialogResult.OK });
            dialog.AcceptButton = cancel;
            dialog.CancelButton = cancel;
            dialog.Controls.Add(text);
            dialog.Controls.Add(message);
            dialog.Controls.Add(buttons);
            ThemeManager.Apply(dialog, ThemeManager.CurrentProfile);
            return dialog.ShowDialog(owner) == DialogResult.OK;
        }

    }
}

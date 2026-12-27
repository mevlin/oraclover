using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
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
                    : new SqlWorksheetForm(connectionString);
                worksheet.Icon = Icon;
                openWorksheets.Add(worksheet);
                worksheet.FormClosed += (_, _) => openWorksheets.Remove(worksheet);
                ThemeManager.Apply(worksheet, ThemeManager.CurrentProfile);
                worksheet.Show(this);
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
                    : new DatabaseObjectsForm(connectionString, Icon);
                openObjectBrowsers.Add(browser);
                browser.FormClosed += (_, _) => openObjectBrowsers.Remove(browser);
                browser.Show(this);
            };
            viewInvalidObjectsItem.Click += (_, _) => ShowDiagnostic(
                "Invalid Objects",
                "SELECT o.OBJECT_NAME, o.OBJECT_TYPE, o.STATUS, " +
                "e.LINE, e.POSITION, e.TEXT AS ERROR_TEXT " +
                "FROM USER_OBJECTS o " +
                "LEFT JOIN USER_ERRORS e ON e.NAME = o.OBJECT_NAME AND e.TYPE = o.OBJECT_TYPE " +
                "WHERE o.STATUS = 'INVALID' " +
                "ORDER BY o.OBJECT_TYPE, o.OBJECT_NAME, e.SEQUENCE");
            recompileInvalidObjectsItem.Click += async (_, _) =>
                await RecompileInvalidObjectsAsync(recompileInvalidObjectsItem);
            databaseLocksItem.Click += (_, _) => ShowDiagnostic(
                "Blocking Sessions",
                "SELECT w.SID AS WAITING_SID, w.SERIAL# AS WAITING_SERIAL, " +
                "w.USERNAME AS WAITING_USER, b.SID AS BLOCKING_SID, " +
                "b.SERIAL# AS BLOCKING_SERIAL, b.USERNAME AS BLOCKING_USER, " +
                "w.EVENT, w.SECONDS_IN_WAIT, w.SQL_ID " +
                "FROM V$SESSION w " +
                "LEFT JOIN V$SESSION b ON b.SID = w.BLOCKING_SESSION " +
                "WHERE w.BLOCKING_SESSION IS NOT NULL " +
                "ORDER BY w.SECONDS_IN_WAIT DESC");
            sessionsItem.Click += (_, _) => ShowDiagnostic(
                "Current User Sessions",
                "SELECT SID, SERIAL#, USERNAME, STATUS, LOGON_TIME, MACHINE, " +
                "PROGRAM, SQL_ID, EVENT " +
                "FROM V$SESSION " +
                "WHERE USERNAME = SYS_CONTEXT('USERENV', 'SESSION_USER') " +
                "ORDER BY LOGON_TIME DESC");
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
                {
                    using OracleConnection connection =
                        new OracleConnection(connectionString);
                    connection.Open();
                    using OracleCommand compileCommand = new OracleCommand(
                        "BEGIN " +
                        "DBMS_UTILITY.COMPILE_SCHEMA(" +
                        "schema => USER, compile_all => FALSE, reuse_settings => TRUE); " +
                        "END;",
                        connection)
                    {
                        CommandTimeout = 0
                    };
                    compileCommand.ExecuteNonQuery();

                    using OracleCommand countCommand = new OracleCommand(
                        "SELECT COUNT(*) FROM USER_OBJECTS WHERE STATUS = 'INVALID'",
                        connection);
                    return Convert.ToInt32(
                        countCommand.ExecuteScalar(), CultureInfo.InvariantCulture);
                });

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
                ShowDiagnostic(
                    "Invalid Objects",
                    "SELECT o.OBJECT_NAME, o.OBJECT_TYPE, o.STATUS, " +
                    "e.LINE, e.POSITION, e.TEXT AS ERROR_TEXT " +
                    "FROM USER_OBJECTS o " +
                    "LEFT JOIN USER_ERRORS e ON e.NAME = o.OBJECT_NAME " +
                    "AND e.TYPE = o.OBJECT_TYPE " +
                    "WHERE o.STATUS = 'INVALID' " +
                    "ORDER BY o.OBJECT_TYPE, o.OBJECT_NAME, e.SEQUENCE");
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

        private async void ShowDiagnostic(string title, string query)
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
                SelectionMode = DataGridViewSelectionMode.FullRowSelect
            };
            resultsWindow.Controls.Add(resultsGrid);
            resultsWindow.Controls.Add(progress);
            resultsWindow.Controls.Add(status);
            ThemeManager.Apply(resultsWindow, ThemeManager.CurrentProfile);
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
            resultsWindow.Show(this);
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
                timer.Stop();
                progress.Visible = false;
                resultsGrid.DataSource = results;
                status.Text = isDemoMode
                    ? $"OFFLINE DEMO - {results.Rows.Count:N0} fictional row(s)."
                    : $"{results.Rows.Count:N0} row(s) returned in {elapsed.Elapsed:hh\\:mm\\:ss}.";
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex, $"Loading diagnostic: {title}");
                if (IsDisposed || Disposing) return;
                if (!resultsWindow.IsDisposed) resultsWindow.Close();
                MessageBox.Show($"Unable to load {title}: {ex.Message}", title,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

    }
}

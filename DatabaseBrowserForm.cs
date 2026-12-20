using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.IO;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Oracle.ManagedDataAccess.Client;
using Oracle.ManagedDataAccess.Types;

namespace Oraclover
{
    public partial class DatabaseBrowserForm : Form
    {
        private const int OracleFetchSizeBytes = 4 * 1024 * 1024;
        private const int MaximumLoadedRows = 500;
        private sealed record SortTerm(string ColumnName, bool Descending);
        private sealed record TableListEntry(
            string TableName,
            long? EstimatedRowCount,
            long AllocatedBytes);

        private readonly string connectionString;
        private readonly bool usesTcps;
        private readonly string connectionIdentity;
        private readonly List<TableListEntry> allTables = new List<TableListEntry>();
        private readonly List<SqlWorksheetForm> openWorksheets = new List<SqlWorksheetForm>();
        private readonly List<DatabaseObjectsForm> openObjectBrowsers =
            new List<DatabaseObjectsForm>();
        private readonly HashSet<string> loadedMetadata = new HashSet<string>();
        private readonly HashSet<string> loadingMetadata = new HashSet<string>();
        private readonly System.Windows.Forms.Timer reconnectTimer =
            new System.Windows.Forms.Timer();
        private DataTable? currentTable;
        private string? currentTableName;
        private long? exactTableRowCount;
        private List<string> currentPrimaryKeyColumns = new List<string>();
        private List<string> currentForeignKeyColumns = new List<string>();
        private string? currentRowIdColumnName;
        private string appliedWhereFilter = "";
        private List<SortTerm> appliedSort = new List<SortTerm>();
        private int metadataRequestVersion;
        private bool editingWithoutPrimaryKey;
        private bool isConnected;
        private bool reconnectCheckInProgress;
        private bool hasMoreRows;
        private bool totalRowCountPending;

        public bool ReturnToLogin { get; private set; }

        public DatabaseBrowserForm(
            string connectionString,
            bool usesTcps,
            string connectionIdentity)
        {
            InitializeComponent();
            this.connectionString = connectionString;
            this.usesTcps = usesTcps;
            this.connectionIdentity = connectionIdentity;
            lstTables.DrawMode = DrawMode.OwnerDrawFixed;
            lstTables.DrawItem += LstTables_DrawItem;
            lblTableSummary.Text = $"Connected as {connectionIdentity}";
            InitializeCellContextMenu();
            InitializeDiagnosticsMenu();
            tableToolbar.SizeChanged += (_, _) => LayoutTableToolbar();
            LayoutTableToolbar();
            ShowIcon = true;
            splitBrowser.Panel2.Resize += (_, _) => UpdateTabHeaderFill();
            tabTableView.SizeChanged += (_, _) => UpdateTabHeaderFill();
            tabTableView.HandleCreated += (_, _) => UpdateTabHeaderFill();
            Shown += (_, _) => UpdateTabHeaderFill();

            Version? appVersion = Assembly.GetExecutingAssembly().GetName().Version;
            string versionText = appVersion != null
                ? $"{appVersion.Major}.{appVersion.Minor}.{appVersion.Build}"
                : "";
            Text = $"Oraclover {versionText} - {connectionIdentity}";

            string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "icon.ico");
            Icon? applicationIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (applicationIcon == null && File.Exists(iconPath))
            {
                applicationIcon = new Icon(iconPath);
            }
            if (applicationIcon != null) Icon = applicationIcon;

            isConnected = TestConnection();
            UpdateConnectionStatus(isConnected);
            if (isConnected) LoadTables();

            lstTables.SelectedIndexChanged += LstTables_SelectedIndexChanged;
            btnCommit.Click += BtnCommit_Click;
            btnRollback.Click += BtnRollback_Click;
            btnEnableEditing.Click += BtnEnableEditing_Click;
            btnRefreshTable.Click += BtnRefreshTable_Click;
            btnExportCsv.Click += BtnExportCsv_Click;
            btnApplyWhere.Click += BtnApplyWhere_Click;
            txtRowFilter.TextChanged += TxtRowFilter_TextChanged;
            gridRows.CellValueChanged += GridRows_CellValueChanged;
            gridRows.CellFormatting += GridRows_CellFormatting;
            gridRows.ColumnHeaderMouseClick += GridRows_ColumnHeaderMouseClick;
            tabTableView.SelectedIndexChanged += TabTableView_SelectedIndexChanged;
            tabTableView.DrawItem += TabTableView_DrawItem;
            FormClosing += DatabaseBrowserForm_FormClosing;
            FormClosed += (_, _) =>
            {
                reconnectTimer.Stop();
                reconnectTimer.Dispose();
            };
            ThemeManager.ProfileChanged += ApplyThemeProfile;
            Disposed += (_, _) => ThemeManager.ProfileChanged -= ApplyThemeProfile;
            reconnectTimer.Interval = 5000;
            reconnectTimer.Tick += ReconnectTimer_Tick;
            UpdateTabHeaderFill();
            ApplyThemeProfile();
            reconnectTimer.Start();
        }

        private void LayoutTableToolbar()
        {
            int fixedWidth =
                tableToolbar.Padding.Horizontal +
                txtRowFilter.Margin.Horizontal +
                lblWhere.Margin.Horizontal + lblWhere.Width +
                txtWhereFilter.Margin.Horizontal +
                btnApplyWhere.Margin.Horizontal + btnApplyWhere.Width +
                btnRefreshTable.Margin.Horizontal + btnRefreshTable.Width +
                btnExportCsv.Margin.Horizontal + btnExportCsv.Width;
            int inputWidth = Math.Max(160, tableToolbar.ClientSize.Width - fixedWidth);
            txtRowFilter.Width = Math.Max(65, (int)(inputWidth * 0.38));
            txtWhereFilter.Width = Math.Max(95, inputWidth - txtRowFilter.Width);
        }

        private void InitializeCellContextMenu()
        {
            ContextMenuStrip contextMenu = new ContextMenuStrip();
            ToolStripMenuItem openContentsItem =
                new ToolStripMenuItem("Open cell contents...");
            openContentsItem.Click += OpenCellContents_Click;
            contextMenu.Items.Add(openContentsItem);

            components ??= new System.ComponentModel.Container();
            components.Add(contextMenu);
            gridRows.CellContextMenuStripNeeded += (_, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex >= 0)
                {
                    gridRows.CurrentCell = gridRows.Rows[e.RowIndex].Cells[e.ColumnIndex];
                    e.ContextMenuStrip = contextMenu;
                }
            };
            gridRows.CellMouseDown += (_, e) =>
            {
                if (e.Button == MouseButtons.Right && e.RowIndex >= 0 && e.ColumnIndex >= 0)
                {
                    gridRows.CurrentCell = gridRows.Rows[e.RowIndex].Cells[e.ColumnIndex];
                }
            };
        }

        private async void OpenCellContents_Click(object? sender, EventArgs e)
        {
            DataGridViewCell? cell = gridRows.CurrentCell;
            string? tableName = currentTableName;
            if (cell == null || tableName == null || cell.RowIndex < 0 ||
                cell.ColumnIndex < 0)
            {
                return;
            }

            DataGridViewColumn? owningColumn = cell.OwningColumn;
            DataGridViewRow? owningRow = cell.OwningRow;
            if (owningColumn == null || owningRow == null) return;

            string columnName = owningColumn.DataPropertyName;
            if (string.IsNullOrEmpty(columnName) ||
                string.Equals(columnName, currentRowIdColumnName, StringComparison.Ordinal))
            {
                return;
            }

            object? value = cell.Value;
            try
            {
                string contents;
                if (value is OracleClob or OracleBlob)
                {
                    contents = await LoadLargeCellContentsAsync(
                        tableName, owningRow, columnName);
                }
                else if (value is byte[])
                {
                    contents = await Task.Run(() => FormatCellContents(value));
                }
                else
                {
                    contents = FormatCellContents(value);
                }
                ShowCellContentsWindow(tableName, columnName, contents);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    $"Unable to open the cell contents: {ex.Message}",
                    "Cell contents",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private async Task<string> LoadLargeCellContentsAsync(
            string tableName,
            DataGridViewRow gridRow,
            string columnName)
        {
            if (gridRow.DataBoundItem is not DataRowView rowView)
            {
                throw new InvalidOperationException(
                    "The selected grid row is not bound to a database row.");
            }

            DataRow row = rowView.Row;
            List<string> whereClauses = new List<string>();
            List<OracleParameter> parameters = new List<OracleParameter>();
            foreach (string keyColumn in currentPrimaryKeyColumns)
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

            if (currentPrimaryKeyColumns.Count == 0)
            {
                if (currentRowIdColumnName == null)
                {
                    throw new InvalidOperationException(
                        $"Cannot identify the selected row in {tableName}.");
                }

                string parameterName = $"rowId{parameters.Count}";
                whereClauses.Add($"ROWIDTOCHAR(ROWID) = :{parameterName}");
                OracleParameter rowIdParameter =
                    new OracleParameter(parameterName, OracleDbType.Varchar2)
                    {
                        Value = row[currentRowIdColumnName, DataRowVersion.Original]
                    };
                parameters.Add(rowIdParameter);
            }

            return await Task.Run(() =>
            {
                using OracleConnection connection = new OracleConnection(connectionString);
                connection.Open();
                using OracleCommand command = new OracleCommand(
                    $"SELECT {QuoteIdentifier(columnName)} FROM {QuoteIdentifier(tableName)} " +
                    $"WHERE {string.Join(" AND ", whereClauses)}",
                    connection);
                command.BindByName = true;
                command.Parameters.AddRange(parameters.ToArray());
                return FormatCellContents(command.ExecuteScalar());
            });
        }

        private static string FormatCellContents(object? value)
        {
            if (value == null || value == DBNull.Value) return "NULL";
            if (value is OracleClob clob)
            {
                using (clob)
                {
                    return clob.IsNull ? "NULL" : clob.Value;
                }
            }
            if (value is OracleBlob blob)
            {
                using (blob)
                {
                    return blob.IsNull
                        ? "NULL"
                        : FormatBinaryContents(blob.Value);
                }
            }
            if (value is byte[] bytes) return FormatBinaryContents(bytes);
            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        }

        private static string FormatBinaryContents(byte[] bytes)
        {
            return $"Binary data ({bytes.Length:N0} bytes), hexadecimal:{Environment.NewLine}" +
                Convert.ToHexString(bytes);
        }

        private void ShowCellContentsWindow(
            string tableName,
            string columnName,
            string contents)
        {
            Form contentsWindow = new Form
            {
                FormBorderStyle = FormBorderStyle.Sizable,
                MaximizeBox = true,
                MinimizeBox = false,
                MinimumSize = new Size(480, 320),
                Size = new Size(900, 600),
                StartPosition = FormStartPosition.CenterParent,
                Text = $"{tableName}.{columnName} - Cell contents"
            };
            TextBox contentTextBox = new TextBox
            {
                AcceptsReturn = true,
                AcceptsTab = true,
                Dock = DockStyle.Fill,
                Font = new Font(FontFamily.GenericMonospace, 9F),
                MaxLength = int.MaxValue,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Text = contents
            };
            contentsWindow.Controls.Add(contentTextBox);
            ThemeManager.Apply(contentsWindow, ThemeManager.CurrentProfile);
            contentsWindow.Show(this);
        }

        private void InitializeDiagnosticsMenu()
        {
            MenuStrip menuStrip = new MenuStrip();
            ToolStripMenuItem diagnosticsMenu = new ToolStripMenuItem("Diagnostics");
            ToolStripMenuItem sqlWorksheetItem = new ToolStripMenuItem("SQL Worksheet...");
            ToolStripMenuItem invalidObjectsItem = new ToolStripMenuItem("Invalid Objects");
            ToolStripMenuItem databaseLocksItem = new ToolStripMenuItem("Blocking Sessions");
            ToolStripMenuItem sessionsItem = new ToolStripMenuItem("Current User Sessions");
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

            sqlWorksheetItem.Click += (_, _) =>
            {
                SqlWorksheetForm worksheet = new SqlWorksheetForm(connectionString)
                {
                    Icon = Icon
                };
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
            disconnectButton.Click += (_, _) =>
            {
                ReturnToLogin = true;
                Close();
            };
            newBrowserWindowItem.Click += (_, _) =>
            {
                DatabaseBrowserForm window = new DatabaseBrowserForm(
                    connectionString, usesTcps, connectionIdentity);
                window.Show(this);
            };
            browseObjectsItem.Click += (_, _) =>
            {
                DatabaseObjectsForm browser =
                    new DatabaseObjectsForm(connectionString, Icon);
                openObjectBrowsers.Add(browser);
                browser.FormClosed += (_, _) => openObjectBrowsers.Remove(browser);
                browser.Show(this);
            };
            invalidObjectsItem.Click += (_, _) => ShowDiagnostic(
                "Invalid Objects",
                "SELECT o.OBJECT_NAME, o.OBJECT_TYPE, o.STATUS, " +
                "e.LINE, e.POSITION, e.TEXT AS ERROR_TEXT " +
                "FROM USER_OBJECTS o " +
                "LEFT JOIN USER_ERRORS e ON e.NAME = o.OBJECT_NAME AND e.TYPE = o.OBJECT_TYPE " +
                "WHERE o.STATUS = 'INVALID' " +
                "ORDER BY o.OBJECT_TYPE, o.OBJECT_NAME, e.SEQUENCE");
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

            diagnosticsMenu.DropDownItems.Add(sqlWorksheetItem);
            diagnosticsMenu.DropDownItems.Add(new ToolStripSeparator());
            diagnosticsMenu.DropDownItems.Add(invalidObjectsItem);
            diagnosticsMenu.DropDownItems.Add(databaseLocksItem);
            diagnosticsMenu.DropDownItems.Add(sessionsItem);
            objectsMenu.DropDownItems.Add(browseObjectsItem);
            windowMenu.DropDownItems.Add(newBrowserWindowItem);
            menuStrip.Items.Add(windowMenu);
            menuStrip.Items.Add(objectsMenu);
            menuStrip.Items.Add(diagnosticsMenu);
            menuStrip.Items.Add(themeButton);
            menuStrip.Items.Add(disconnectButton);
            menuStrip.Dock = DockStyle.Top;
            menuStrip.Name = "menuDiagnostics";
            MainMenuStrip = menuStrip;
            Controls.Add(menuStrip);
            Controls.SetChildIndex(menuStrip, 0);
        }

        private void ShowDiagnostic(string title, string query)
        {
            try
            {
                DataTable results = new DataTable();
                using (OracleConnection connection = new OracleConnection(connectionString))
                {
                    connection.Open();
                    using OracleCommand command = new OracleCommand(query, connection);
                    using OracleDataReader reader = command.ExecuteReader();
                    results.Load(reader);
                }

                using Form resultsWindow = new Form
                {
                    Text = title,
                    StartPosition = FormStartPosition.CenterParent,
                    Size = new Size(1100, 650),
                    MinimumSize = new Size(700, 400),
                    FormBorderStyle = FormBorderStyle.Sizable,
                    MaximizeBox = true,
                    Icon = Icon
                };
                DataGridView resultsGrid = new DataGridView
                {
                    AllowUserToAddRows = false,
                    AllowUserToDeleteRows = false,
                    AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
                    Dock = DockStyle.Fill,
                    ReadOnly = true,
                    SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                    DataSource = results
                };
                resultsWindow.Controls.Add(resultsGrid);
                ThemeManager.Apply(resultsWindow, ThemeManager.CurrentProfile);
                resultsWindow.ShowDialog(this);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Unable to load {title}: {ex.Message}", title,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private bool TestConnection()
        {
            try
            {
                using OracleConnection connection = new OracleConnection(connectionString);
                connection.Open();
                using OracleCommand command = new OracleCommand("SELECT 1 FROM DUAL", connection);
                command.ExecuteScalar();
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
            lblStatus.ForeColor = ThemeManager.ParseColor(ThemeManager.CurrentProfile.Foreground);
            string transport = usesTcps ? "TCPS" : "TCP";
            lblStatus.Text = isConnected
                ? $"Connected | {transport}"
                : $"Reconnecting | {transport}";
        }

        private async void ReconnectTimer_Tick(object? sender, EventArgs e)
        {
            if (reconnectCheckInProgress || IsDisposed || Disposing) return;

            reconnectCheckInProgress = true;
            try
            {
                bool connectionAvailable = await Task.Run(TestConnection);
                if (IsDisposed || Disposing) return;

                bool wasConnected = isConnected;
                isConnected = connectionAvailable;
                UpdateConnectionStatus(isConnected);
                if (!wasConnected && isConnected)
                {
                    LoadTables(preserveSelection: true);
                }
            }
            finally
            {
                reconnectCheckInProgress = false;
            }
        }

        private void ApplyThemeProfile()
        {
            ThemeManager.Apply(this, ThemeManager.CurrentProfile);
            lstTables.ItemHeight = Math.Max(36, lstTables.Font.Height * 2 + 8);
            UpdateConnectionStatus(isConnected);
            tabTableView.Invalidate();
            UpdateTabHeaderFill();
            foreach (SqlWorksheetForm worksheet in openWorksheets)
            {
                ThemeManager.Apply(worksheet, ThemeManager.CurrentProfile);
            }
            foreach (DatabaseObjectsForm browser in openObjectBrowsers)
            {
                ThemeManager.Apply(browser, ThemeManager.CurrentProfile);
            }
        }

        private void TabTableView_DrawItem(object? sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= tabTableView.TabPages.Count) return;

            bool selected = (e.State & DrawItemState.Selected) != 0;
            ThemeProfile profile = ThemeManager.CurrentProfile;
            Color background = ThemeManager.ParseColor(
                selected ? profile.Surface : profile.Background);
            Color foreground = ThemeManager.ParseColor(profile.Foreground);
            Color border = ThemeManager.ParseColor(profile.Border);

            using SolidBrush backgroundBrush = new SolidBrush(background);
            using Pen borderPen = new Pen(border);
            e.Graphics.FillRectangle(backgroundBrush, e.Bounds);
            e.Graphics.DrawRectangle(borderPen,
                e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1);
            TextRenderer.DrawText(
                e.Graphics,
                tabTableView.TabPages[e.Index].Text,
                e.Font,
                e.Bounds,
                foreground,
                TextFormatFlags.HorizontalCenter |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis);
        }

        private void UpdateTabHeaderFill()
        {
            if (!splitBrowser.Panel2.IsHandleCreated ||
                !tabTableView.IsHandleCreated ||
                tabTableView.TabPages.Count == 0)
            {
                return;
            }

            Rectangle lastTab = tabTableView.GetTabRect(tabTableView.TabPages.Count - 1);
            int left = tabTableView.Left + lastTab.Right - 1;
            int width = splitBrowser.Panel2.ClientSize.Width - left;
            if (width <= 0)
            {
                tabHeaderFill.Visible = false;
                return;
            }

            tabHeaderFill.Bounds = new Rectangle(
                left,
                tabTableView.Top + lastTab.Top,
                width,
                lastTab.Height);
            tabHeaderFill.BackColor = ThemeManager.ParseColor(
                ThemeManager.CurrentProfile.Background);
            tabHeaderFill.Visible = true;
            tabHeaderFill.BringToFront();
        }

        private void LoadTables(bool preserveSelection = false)
        {
            try
            {
                allTables.Clear();
                lstTables.Items.Clear();

                using OracleConnection connection = new OracleConnection(connectionString);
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
                    long allocatedBytes = reader.GetInt64(2);
                    TableListEntry tableEntry = new TableListEntry(
                        tableName, estimatedRowCount, allocatedBytes);
                    allTables.Add(tableEntry);
                    lstTables.Items.Add(tableEntry);
                }

                if (preserveSelection) RestoreTableSelection();
            }
            catch (Exception ex)
            {
                isConnected = false;
                UpdateConnectionStatus(false);
                MessageBox.Show($"Error loading tables: {ex.Message}", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async void LstTables_SelectedIndexChanged(object? sender, EventArgs e)
        {
            if (lstTables.SelectedItem is not TableListEntry selectedTableEntry ||
                selectedTableEntry.TableName == currentTableName)
            {
                return;
            }

            string selectedTable = selectedTableEntry.TableName;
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

            await LoadTableAsync(selectedTable);
        }

        private async Task LoadTableAsync(
            string tableName,
            bool preserveFilters = false,
            string? requestedWhereFilter = null,
            List<SortTerm>? requestedSort = null,
            string? requestedWhereText = null)
        {
            string previousTextFilter = preserveFilters ? txtRowFilter.Text : "";
            string previousWhereText = requestedWhereText ??
                (preserveFilters ? txtWhereFilter.Text : "");
            string previousWhereFilter = requestedWhereFilter ??
                (preserveFilters ? appliedWhereFilter : "");
            List<SortTerm> previousSort = requestedSort ??
                (preserveFilters ? new List<SortTerm>(appliedSort) : new List<SortTerm>());

            bool tablesWereEnabled = lstTables.Enabled;
            bool searchWasEnabled = txtSearch.Enabled;
            bool toolbarWasEnabled = tableToolbar.Enabled;
            bool actionsWereEnabled = actionPanel.Enabled;
            bool gridWasEnabled = gridRows.Enabled;
            lstTables.Enabled = false;
            txtSearch.Enabled = false;
            tableToolbar.Enabled = false;
            actionPanel.Enabled = false;
            gridRows.Enabled = false;
            UseWaitCursor = true;
            lblTableInfo.Text = $"Loading {tableName}...";

            try
            {
                var loaded = await Task.Run(() =>
                {
                    DataTable table = new DataTable();
                    List<string> primaryKeyColumns;
                    List<string> foreignKeyColumns;
                    string? rowIdColumnName = null;
                    bool hasMoreRows = false;

                    using (OracleConnection connection = new OracleConnection(connectionString))
                    {
                        connection.Open();

                        (primaryKeyColumns, foreignKeyColumns) =
                            LoadKeyColumns(connection, tableName);
                        string selectFrom;
                        if (primaryKeyColumns.Count == 0)
                        {
                            rowIdColumnName =
                                $"ORACLOVER_ROWID_{Guid.NewGuid():N}".ToUpperInvariant();
                            selectFrom =
                                $"SELECT t.*, ROWIDTOCHAR(t.ROWID) AS {QuoteIdentifier(rowIdColumnName)} " +
                                $"FROM {QuoteIdentifier(tableName)} t";
                        }
                        else
                        {
                            selectFrom = $"SELECT * FROM {QuoteIdentifier(tableName)}";
                        }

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
                        string selectQuery =
                            $"SELECT * FROM ({selectFrom}{whereClause}{orderByClause}) " +
                            $"WHERE ROWNUM <= {MaximumLoadedRows + 1}";

                        using (OracleCommand command = new OracleCommand(selectQuery, connection))
                        using (OracleDataAdapter adapter = new OracleDataAdapter(command))
                        {
                            command.FetchSize = OracleFetchSizeBytes;
                            adapter.AcceptChangesDuringFill = false;
                            table.BeginLoadData();
                            try
                            {
                                adapter.Fill(table);
                            }
                            finally
                            {
                                table.EndLoadData();
                            }
                            hasMoreRows = table.Rows.Count > MaximumLoadedRows;
                            if (hasMoreRows)
                            {
                                table.Rows.RemoveAt(MaximumLoadedRows);
                            }
                            table.AcceptChanges();
                        }
                    }

                    return (
                        Table: table,
                        PrimaryKeyColumns: primaryKeyColumns,
                        ForeignKeyColumns: foreignKeyColumns,
                        RowIdColumnName: rowIdColumnName,
                        HasMoreRows: hasMoreRows);
                });

                if (IsDisposed || Disposing) return;
                currentTableName = tableName;
                metadataRequestVersion++;
                hasMoreRows = loaded.HasMoreRows;
                exactTableRowCount = hasMoreRows ? null : loaded.Table.Rows.Count;
                totalRowCountPending = hasMoreRows;
                loadedMetadata.Clear();
                loadingMetadata.Clear();
                currentPrimaryKeyColumns = loaded.PrimaryKeyColumns;
                currentForeignKeyColumns = loaded.ForeignKeyColumns;
                currentRowIdColumnName = loaded.RowIdColumnName;
                editingWithoutPrimaryKey = false;
                gridConstraints.DataSource = null;
                gridTriggers.DataSource = null;
                gridIndexes.DataSource = null;
                gridTableDetails.DataSource = null;
                gridColumns.DataSource = null;
                BindLoadedTable(
                    loaded.Table,
                    previousTextFilter,
                    previousWhereText,
                    previousWhereFilter,
                    previousSort);
                _ = LoadSelectedMetadataAsync();
                if (hasMoreRows)
                {
                    _ = LoadExactTableRowCountAsync(
                        tableName, previousWhereFilter, metadataRequestVersion);
                }
            }
            catch (Exception ex)
            {
                if (IsDisposed || Disposing) return;
                RestoreTableSelection();
                MessageBox.Show($"Error loading table {tableName}: {ex.Message}", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (!IsDisposed && !Disposing)
                {
                    lstTables.Enabled = tablesWereEnabled;
                    txtSearch.Enabled = searchWasEnabled;
                    tableToolbar.Enabled = toolbarWasEnabled;
                    actionPanel.Enabled = actionsWereEnabled;
                    gridRows.Enabled = gridWasEnabled;
                    UseWaitCursor = false;
                }
            }
        }

        private void BindLoadedTable(
            DataTable table,
            string textFilter,
            string whereText,
            string whereFilter,
            List<SortTerm> sort)
        {
            currentTable = table;
            appliedWhereFilter = whereFilter;
            appliedSort = new List<SortTerm>(sort);
            txtRowFilter.Text = textFilter;
            txtWhereFilter.Text = whereText;
            table.DefaultView.RowFilter = BuildRowFilter(table, textFilter);
            table.DefaultView.Sort = "";
            BindRowsGrid(table);
            foreach (DataGridViewColumn column in gridRows.Columns)
            {
                column.SortMode = DataGridViewColumnSortMode.Programmatic;
                column.HeaderCell.SortGlyphDirection = SortOrder.None;
            }
            UpdateSortGlyphs();
            ApplyColumnStyles(currentPrimaryKeyColumns, currentForeignKeyColumns);
            if (currentRowIdColumnName != null)
            {
                DataGridViewColumn? rowIdColumn =
                    gridRows.Columns[currentRowIdColumnName];
                if (rowIdColumn != null) rowIdColumn.Visible = false;
            }
            gridRows.AutoResizeColumns(DataGridViewAutoSizeColumnsMode.ColumnHeader);

            bool canEdit = currentPrimaryKeyColumns.Count > 0;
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

            gridRows.DataSource = table;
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

        private static (List<string> PrimaryKeyColumns, List<string> ForeignKeyColumns)
            LoadKeyColumns(OracleConnection connection, string tableName)
        {
            List<string> primaryKeyColumns = new List<string>();
            List<string> foreignKeyColumns = new List<string>();
            using OracleCommand command = new OracleCommand(
                "SELECT cc.COLUMN_NAME, c.CONSTRAINT_TYPE " +
                "FROM USER_CONSTRAINTS c " +
                "JOIN USER_CONS_COLUMNS cc ON cc.CONSTRAINT_NAME = c.CONSTRAINT_NAME " +
                "WHERE c.TABLE_NAME = :tableName AND c.CONSTRAINT_TYPE IN ('P', 'R') " +
                "ORDER BY CASE c.CONSTRAINT_TYPE WHEN 'P' THEN 0 ELSE 1 END, cc.POSITION",
                connection);
            command.BindByName = true;
            command.Parameters.Add("tableName", OracleDbType.Varchar2).Value = tableName;

            using OracleDataReader reader = command.ExecuteReader();
            while (reader.Read())
            {
                List<string> columns = reader.GetString(1) == "P"
                    ? primaryKeyColumns
                    : foreignKeyColumns;
                columns.Add(reader.GetString(0));
            }

            return (primaryKeyColumns, foreignKeyColumns);
        }

        private void TabTableView_SelectedIndexChanged(object? sender, EventArgs e)
        {
            _ = LoadSelectedMetadataAsync();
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
                    connection.Open();
                    string whereClause = whereFilter.Length == 0
                        ? ""
                        : $" WHERE {whereFilter}";
                    using OracleCommand command = new OracleCommand(
                        $"SELECT COUNT(*) FROM {QuoteIdentifier(tableName)}{whereClause}",
                        connection);
                    using OracleDataReader reader = command.ExecuteReader();
                    if (!reader.Read())
                    {
                        throw new InvalidOperationException(
                            "The row-count query returned no result.");
                    }
                    return reader.GetInt64(0);
                });

                if (!IsCurrentTableRequest(tableName, requestVersion)) return;
                exactTableRowCount = totalRows;
            }
            catch (Exception ex)
            {
                if (!IsCurrentTableRequest(tableName, requestVersion)) return;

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

        private async Task LoadSelectedMetadataAsync()
        {
            if (currentTableName == null || tabTableView.SelectedTab == null) return;

            (DataGridView Grid, string Query)? metadata =
                GetMetadataRequest(tabTableView.SelectedTab);
            if (metadata == null) return;

            string tableName = currentTableName;
            string key = tabTableView.SelectedTab.Name;
            int requestVersion = metadataRequestVersion;
            if (loadedMetadata.Contains(key) || !loadingMetadata.Add(key)) return;

            try
            {
                DataTable results = await Task.Run(() =>
                {
                    using OracleConnection connection = new OracleConnection(connectionString);
                    connection.Open();
                    return LoadMetadataTable(connection, tableName, metadata.Value.Query);
                });

                if (IsDisposed || Disposing ||
                    requestVersion != metadataRequestVersion ||
                    !string.Equals(currentTableName, tableName, StringComparison.Ordinal))
                {
                    return;
                }

                metadata.Value.Grid.DataSource = results;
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

        private void ApplyColumnStyles(
            IReadOnlyCollection<string> primaryKeyColumns,
            IReadOnlyCollection<string> foreignKeyColumns)
        {
            HashSet<string> primaryKeys = new HashSet<string>(
                primaryKeyColumns, StringComparer.OrdinalIgnoreCase);
            HashSet<string> foreignKeys = new HashSet<string>(
                foreignKeyColumns, StringComparer.OrdinalIgnoreCase);

            foreach (DataGridViewColumn column in gridRows.Columns)
            {
                bool isPrimaryKey = primaryKeys.Contains(column.Name);
                bool isForeignKey = foreignKeys.Contains(column.Name);
                DataColumn? dataColumn = currentTable?.Columns[column.DataPropertyName];
                bool isLargeObject = dataColumn != null &&
                    IsLargeObjectType(dataColumn.DataType);
                column.ReadOnly = isPrimaryKey || isLargeObject ||
                    string.Equals(column.Name, currentRowIdColumnName, StringComparison.OrdinalIgnoreCase);

                FontStyle style = FontStyle.Regular;
                if (isPrimaryKey) style |= FontStyle.Bold;
                if (isPrimaryKey || isForeignKey) style |= FontStyle.Italic;
                if (style != FontStyle.Regular)
                {
                    column.DefaultCellStyle.Font = new Font(gridRows.Font, style);
                }
            }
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
                (currentPrimaryKeyColumns.Count == 0 && !editingWithoutPrimaryKey))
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
                            currentPrimaryKeyColumns, currentRowIdColumnName, row);
                    }

                    transaction.Commit();
                    currentTable.AcceptChanges();
                    UpdateTableInfo();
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
            string? rowIdColumnName,
            DataRow row)
        {
            List<string> setClauses = new List<string>();
            List<OracleParameter> parameters = new List<OracleParameter>();

            foreach (DataColumn column in row.Table.Columns)
            {
                if (column.ColumnName == rowIdColumnName)
                {
                    continue;
                }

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

            if (primaryKeyColumns.Count == 0)
            {
                if (rowIdColumnName == null)
                {
                    throw new InvalidOperationException(
                        $"Cannot safely identify a row in {tableName} without a primary key or ROWID.");
                }

                string parameterName = $"rowId{parameters.Count}";
                whereClauses.Add($"ROWIDTOCHAR(ROWID) = :{parameterName}");
                OracleParameter rowIdParameter =
                    new OracleParameter(parameterName, OracleDbType.Varchar2);
                rowIdParameter.Value = row[rowIdColumnName, DataRowVersion.Original];
                parameters.Add(rowIdParameter);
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

        private async void BtnRefreshTable_Click(object? sender, EventArgs e)
        {
            if (currentTableName == null) return;
            if (!gridRows.EndEdit())
            {
                MessageBox.Show("Correct or roll back the invalid cell value before refreshing.",
                    "Cannot refresh", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (currentTable?.GetChanges(DataRowState.Modified) != null)
            {
                DialogResult result = MessageBox.Show(
                    "Refreshing will discard staged edits. Continue?",
                    "Discard staged edits",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2);
                if (result != DialogResult.Yes) return;
            }

            await LoadTableAsync(currentTableName, preserveFilters: true);
        }

        private void BtnExportCsv_Click(object? sender, EventArgs e)
        {
            if (currentTable == null || currentTableName == null) return;

            using SaveFileDialog dialog = new SaveFileDialog
            {
                AddExtension = true,
                DefaultExt = "csv",
                FileName = $"{currentTableName}.csv",
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                OverwritePrompt = true
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                List<DataGridViewColumn> columns = new List<DataGridViewColumn>();
                foreach (DataGridViewColumn column in gridRows.Columns)
                {
                    if (column.Visible &&
                        !string.Equals(column.Name, currentRowIdColumnName, StringComparison.Ordinal))
                    {
                        columns.Add(column);
                    }
                }

                using StreamWriter writer = new StreamWriter(dialog.FileName, false, new UTF8Encoding(true));
                writer.WriteLine(string.Join(",", columns.ConvertAll(column => EscapeCsv(column.HeaderText))));
                foreach (DataGridViewRow row in gridRows.Rows)
                {
                    if (row.IsNewRow) continue;

                    List<string> values = new List<string>(columns.Count);
                    foreach (DataGridViewColumn column in columns)
                    {
                        values.Add(EscapeCsv(row.Cells[column.Index].Value));
                    }
                    writer.WriteLine(string.Join(",", values));
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Unable to export CSV: {ex.Message}", "Export failed",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void TxtRowFilter_TextChanged(object? sender, EventArgs e)
        {
            if (currentTable == null) return;

            currentTable.DefaultView.RowFilter = BuildRowFilter(
                currentTable, txtRowFilter.Text.Trim());
            UpdateTableInfo();
        }

        private async void GridRows_ColumnHeaderMouseClick(
            object? sender,
            DataGridViewCellMouseEventArgs e)
        {
            if (currentTable == null || currentTableName == null ||
                e.ColumnIndex < 0 || e.ColumnIndex >= gridRows.Columns.Count)
            {
                return;
            }

            DataGridViewColumn column = gridRows.Columns[e.ColumnIndex];
            string columnName = column.DataPropertyName;
            if (string.IsNullOrEmpty(columnName) ||
                string.Equals(columnName, currentRowIdColumnName, StringComparison.Ordinal))
            {
                return;
            }

            bool descending = appliedSort.Count > 0 &&
                string.Equals(
                    appliedSort[0].ColumnName,
                    columnName,
                    StringComparison.OrdinalIgnoreCase) &&
                !appliedSort[0].Descending;
            if (!ConfirmDiscardStagedChanges("Sorting the table"))
            {
                return;
            }

            await LoadTableAsync(
                currentTableName,
                preserveFilters: true,
                requestedSort: new List<SortTerm>
                {
                    new SortTerm(columnName, descending)
                });
        }

        private async void BtnApplyWhere_Click(object? sender, EventArgs e)
        {
            if (currentTable == null || currentTableName == null) return;

            try
            {
                (string Filter, List<SortTerm> Sort) expression =
                    ParseWhereAndOrder(txtWhereFilter.Text, currentTable);
                if (!ConfirmDiscardStagedChanges("Applying the database filter or sort"))
                {
                    return;
                }

                await LoadTableAsync(
                    currentTableName,
                    preserveFilters: true,
                    requestedWhereFilter: expression.Filter,
                    requestedSort: expression.Sort,
                    requestedWhereText: txtWhereFilter.Text);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Invalid filter or ordering expression: {ex.Message}", "Filter rows",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static (string Filter, List<SortTerm> Sort) ParseWhereAndOrder(
            string input,
            DataTable table)
        {
            string expression = input.Trim();
            if (expression.Length == 0) return ("", new List<SortTerm>());
            if (expression.Contains(';'))
            {
                throw new FormatException("Semicolons are not allowed in this field.");
            }

            bool hasWhereKeyword = StartsWithKeyword(expression, "WHERE");
            if (hasWhereKeyword)
            {
                expression = expression.Substring("WHERE".Length).TrimStart();
            }

            int orderByIndex = FindOrderByClause(expression);
            string filter = orderByIndex < 0
                ? expression.Trim()
                : expression.Substring(0, orderByIndex).Trim();
            string orderBy = orderByIndex < 0
                ? ""
                : expression.Substring(GetOrderByTermsStart(expression, orderByIndex)).Trim();

            if (hasWhereKeyword && filter.Length == 0)
            {
                throw new FormatException("Enter a condition after WHERE.");
            }
            if (orderByIndex >= 0 && orderBy.Length == 0)
            {
                throw new FormatException("Enter at least one column after ORDER BY.");
            }

            List<SortTerm> sort = NormalizeOrderBy(orderBy, table);
            return (filter, sort);
        }

        private static List<SortTerm> NormalizeOrderBy(string orderBy, DataTable table)
        {
            if (orderBy.Length == 0) return new List<SortTerm>();

            string[] terms = orderBy.Split(',');
            List<SortTerm> sortTerms = new List<SortTerm>(terms.Length);
            foreach (string term in terms)
            {
                string[] parts = term.Split(
                    (char[]?)null, StringSplitOptions.RemoveEmptyEntries) ??
                    Array.Empty<string>();
                if (parts.Length is < 1 or > 2)
                {
                    throw new FormatException(
                        "ORDER BY accepts column names with optional ASC or DESC directions.");
                }

                string direction = parts.Length == 1
                    ? "ASC"
                    : parts[1].ToUpperInvariant();
                if (direction is not "ASC" and not "DESC" ||
                    !IsSimpleColumnIdentifier(parts[0]))
                {
                    throw new FormatException(
                        "ORDER BY accepts column names with optional ASC or DESC directions.");
                }

                DataColumn? column = null;
                foreach (DataColumn candidate in table.Columns)
                {
                    if (string.Equals(
                        candidate.ColumnName,
                        parts[0],
                        StringComparison.OrdinalIgnoreCase))
                    {
                        column = candidate;
                        break;
                    }
                }

                if (column == null)
                {
                    throw new FormatException(
                        $"Column '{parts[0]}' is not present in the loaded table.");
                }

                sortTerms.Add(new SortTerm(column.ColumnName, direction == "DESC"));
            }

            return sortTerms;
        }

        private static bool IsSimpleColumnIdentifier(string value)
        {
            if (value.Length == 0 ||
                !(char.IsLetter(value[0]) || value[0] is '_' or '$' or '#'))
            {
                return false;
            }

            for (int i = 1; i < value.Length; i++)
            {
                if (!(char.IsLetterOrDigit(value[i]) || value[i] is '_' or '$' or '#'))
                {
                    return false;
                }
            }

            return true;
        }

        private static int FindOrderByClause(string expression)
        {
            bool inString = false;
            bool inBracketedIdentifier = false;
            for (int i = 0; i < expression.Length; i++)
            {
                char character = expression[i];
                if (inString)
                {
                    if (character == '\'' &&
                        i + 1 < expression.Length &&
                        expression[i + 1] == '\'')
                    {
                        i++;
                    }
                    else if (character == '\'')
                    {
                        inString = false;
                    }

                    continue;
                }

                if (inBracketedIdentifier)
                {
                    if (character == '\\' && i + 1 < expression.Length)
                    {
                        i++;
                    }
                    else if (character == ']')
                    {
                        inBracketedIdentifier = false;
                    }

                    continue;
                }

                if (character == '\'')
                {
                    inString = true;
                    continue;
                }

                if (character == '[')
                {
                    inBracketedIdentifier = true;
                    continue;
                }

                if (MatchesKeywordAt(expression, i, "ORDER"))
                {
                    int byIndex = i + "ORDER".Length;
                    if (byIndex >= expression.Length ||
                        !char.IsWhiteSpace(expression[byIndex]))
                    {
                        continue;
                    }

                    while (byIndex < expression.Length &&
                        char.IsWhiteSpace(expression[byIndex]))
                    {
                        byIndex++;
                    }

                    if (MatchesKeywordAt(expression, byIndex, "BY"))
                    {
                        return i;
                    }
                }
            }

            return -1;
        }

        private static int GetOrderByTermsStart(string expression, int orderByIndex)
        {
            int index = orderByIndex + "ORDER".Length;
            while (index < expression.Length && char.IsWhiteSpace(expression[index])) index++;
            index += "BY".Length;
            while (index < expression.Length && char.IsWhiteSpace(expression[index])) index++;
            return index;
        }

        private static bool StartsWithKeyword(string expression, string keyword)
        {
            return MatchesKeywordAt(expression, 0, keyword);
        }

        private static bool MatchesKeywordAt(string expression, int index, string keyword)
        {
            if (index < 0 || index + keyword.Length > expression.Length ||
                !expression.AsSpan(index, keyword.Length).Equals(
                    keyword.AsSpan(), StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            int end = index + keyword.Length;
            return (index == 0 || !IsIdentifierCharacter(expression[index - 1])) &&
                (end == expression.Length || !IsIdentifierCharacter(expression[end]));
        }

        private static bool IsIdentifierCharacter(char character)
        {
            return char.IsLetterOrDigit(character) || character is '_' or '$' or '#';
        }

        private string BuildRowFilter(DataTable table, string searchText)
        {
            if (searchText.Length == 0) return "";

            StringBuilder escapedSearch = new StringBuilder();
            foreach (char character in searchText)
            {
                switch (character)
                {
                    case '\'':
                        escapedSearch.Append("''");
                        break;
                    case '[':
                        escapedSearch.Append("[[]");
                        break;
                    case '%':
                        escapedSearch.Append("[%]");
                        break;
                    case '*':
                        escapedSearch.Append("[*]");
                        break;
                    default:
                        escapedSearch.Append(character);
                        break;
                }
            }

            List<string> expressions = new List<string>();
            foreach (DataColumn column in table.Columns)
            {
                if (column.DataType != typeof(string) ||
                    string.Equals(column.ColumnName, currentRowIdColumnName, StringComparison.Ordinal))
                {
                    continue;
                }

                string escapedColumn = column.ColumnName.Replace("]", "]]");
                expressions.Add($"[{escapedColumn}] LIKE '%{escapedSearch}%'");
            }

            return string.Join(" OR ", expressions);
        }

        private static string EscapeCsv(object? value)
        {
            string text = value == null || value == DBNull.Value
                ? ""
                : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";

            if (StartsWithSpreadsheetFormula(text))
            {
                text = "'" + text;
            }

            return $"\"{text.Replace("\"", "\"\"")}\"";
        }

        private static bool StartsWithSpreadsheetFormula(string value)
        {
            foreach (char character in value)
            {
                if (char.IsWhiteSpace(character) || char.IsControl(character))
                {
                    continue;
                }

                return character is '=' or '+' or '-' or '@';
            }

            return false;
        }

        private void BtnEnableEditing_Click(object? sender, EventArgs e)
        {
            if (currentTable == null ||
                currentPrimaryKeyColumns.Count > 0 ||
                currentRowIdColumnName == null)
            {
                return;
            }

            DialogResult result = MessageBox.Show(
                "This table has no primary key. Edits will target the loaded Oracle ROWID instead. " +
                "If rows are reorganized before committing, the update will fail rather than guess which row to change. " +
                "Enable editing anyway?",
                "Edit table without a primary key",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes) return;

            editingWithoutPrimaryKey = true;
            gridRows.ReadOnly = false;
            btnEnableEditing.Visible = false;
            UpdateTableInfo();
            UpdateActionButtons();
        }

        private void GridRows_CellValueChanged(object? sender, DataGridViewCellEventArgs e)
        {
            UpdateActionButtons();
        }

        private void GridRows_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.Value is byte[] bytes)
            {
                e.Value = $"Binary data ({bytes.Length:N0} bytes) - right-click to view";
                e.FormattingApplied = true;
                return;
            }
            if (e.Value is OracleBlob)
            {
                e.Value = "BLOB - right-click to view";
                e.FormattingApplied = true;
                return;
            }
            if (e.Value is OracleClob)
            {
                e.Value = "CLOB - right-click to view";
                e.FormattingApplied = true;
                return;
            }

            if ((e.Value == null || e.Value == DBNull.Value) && e.CellStyle != null)
            {
                e.CellStyle.ForeColor = ThemeManager.ParseColor(
                    ThemeManager.CurrentProfile.Background).GetBrightness() < 0.5F
                    ? Color.FromArgb(130, 130, 130)
                    : SystemColors.GrayText;
            }
        }

        private bool HasStagedChanges()
        {
            gridRows.EndEdit();
            return currentTable?.GetChanges(DataRowState.Modified) != null;
        }

        private bool ConfirmDiscardStagedChanges(string operation)
        {
            if (!gridRows.EndEdit())
            {
                MessageBox.Show(
                    "Correct or roll back the invalid cell value before continuing.",
                    "Cannot continue",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return false;
            }

            if (currentTable?.GetChanges(DataRowState.Modified) == null)
            {
                return true;
            }

            return MessageBox.Show(
                this,
                $"{operation} will discard staged edits. Continue?",
                "Discard staged edits",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        private void UpdateActionButtons()
        {
            UpdateTableInfo();
            bool canCommit = currentTable != null &&
                (currentPrimaryKeyColumns.Count > 0 || editingWithoutPrimaryKey) &&
                currentTable.GetChanges(DataRowState.Modified) != null;
            btnCommit.Enabled = canCommit;
            btnRollback.Enabled = canCommit;
        }

        private void UpdateTableInfo()
        {
            if (currentTable == null || currentTableName == null)
            {
                lblTableInfo.Text = "Select a table to view its columns and rows.";
                lblTableSummary.Text = $"Connected as {connectionIdentity}";
                btnRefreshTable.Enabled = false;
                btnExportCsv.Enabled = false;
                btnApplyWhere.Enabled = false;
                return;
            }

            int columnCount = currentTable.Columns.Count -
                (currentRowIdColumnName == null ? 0 : 1);
            int visibleRows = currentTable.DefaultView.Count;
            int totalRows = currentTable.Rows.Count;
            string rowCount;
            if (hasMoreRows)
            {
                string loadedRows = visibleRows == totalRows
                    ? $"First {totalRows:N0} rows"
                    : $"{visibleRows:N0} visible in first {totalRows:N0} loaded";
                string totalCount = exactTableRowCount.HasValue
                    ? $"{exactTableRowCount.Value:N0} " +
                        (appliedWhereFilter.Length > 0 ? "matching rows" : "total rows")
                    : totalRowCountPending
                        ? $"more than {totalRows:N0} " +
                            (appliedWhereFilter.Length > 0 ? "matching" : "total") +
                            " rows; counting..."
                        : $"more than {totalRows:N0} " +
                            (appliedWhereFilter.Length > 0 ? "matching" : "total") +
                            " rows; exact count unavailable";
                rowCount = $"{loadedRows}; {totalCount}";
            }
            else
            {
                rowCount = visibleRows == totalRows
                    ? $"{totalRows:N0} rows"
                    : $"{visibleRows:N0} of {totalRows:N0} rows";
            }
            string editStatus = currentPrimaryKeyColumns.Count > 0
                ? ""
                : editingWithoutPrimaryKey
                    ? " (editing by ROWID; no primary key)"
                    : currentRowIdColumnName != null
                        ? " (read-only: no primary key; editing by ROWID is available)"
                        : " (read-only: no primary key or usable ROWID)";
            bool changesPending = currentTable.GetChanges(DataRowState.Modified) != null;
            lblTableInfo.Text =
                $"{currentTableName} — {columnCount} columns, {rowCount}{editStatus}" +
                (changesPending ? " | staged edits not committed" : "");
            lblTableSummary.Text = $"Connected as {connectionIdentity}" +
                (changesPending ? " | staged edits not committed" : "");
            btnRefreshTable.Enabled = true;
            btnExportCsv.Enabled = true;
            btnApplyWhere.Enabled = true;
        }

        private void RestoreTableSelection()
        {
            if (currentTableName == null) return;

            for (int i = 0; i < lstTables.Items.Count; i++)
            {
                if (lstTables.Items[i] is TableListEntry tableEntry &&
                    string.Equals(tableEntry.TableName, currentTableName,
                        StringComparison.OrdinalIgnoreCase))
                {
                    lstTables.SelectedIndex = i;
                    return;
                }
            }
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

            string rowCount = tableEntry.EstimatedRowCount.HasValue
                ? $"Rows: ~{tableEntry.EstimatedRowCount.Value:N0}"
                : "Rows: no statistics";
            string details =
                $"{rowCount}  |  Allocated data: {FormatStorageSize(tableEntry.AllocatedBytes)}";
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

        private void DatabaseBrowserForm_FormClosing(object? sender, FormClosingEventArgs e)
        {
            if (!HasStagedChanges()) return;

            DialogResult result = MessageBox.Show(
                "There are edits that have not been committed. Discard them and close?",
                "Uncommitted edits",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes)
            {
                ReturnToLogin = false;
                e.Cancel = true;
            }
        }

        private static string QuoteIdentifier(string identifier)
        {
            return $"\"{identifier.Replace("\"", "\"\"")}\"";
        }
    }
}

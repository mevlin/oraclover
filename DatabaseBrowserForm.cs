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

namespace Oraclover
{
    public partial class DatabaseBrowserForm : Form
    {
        private const int OracleFetchSizeBytes = 1024 * 1024;
        private readonly string connectionString;
        private readonly List<string> allTables = new List<string>();
        private readonly List<SqlWorksheetForm> openWorksheets = new List<SqlWorksheetForm>();
        private readonly List<DatabaseObjectsForm> openObjectBrowsers =
            new List<DatabaseObjectsForm>();
        private readonly HashSet<string> loadedMetadata = new HashSet<string>();
        private readonly HashSet<string> loadingMetadata = new HashSet<string>();
        private DataTable? currentTable;
        private string? currentTableName;
        private List<string> currentPrimaryKeyColumns = new List<string>();
        private List<string> currentForeignKeyColumns = new List<string>();
        private string? currentRowIdColumnName;
        private string appliedWhereFilter = "";
        private string appliedSort = "";
        private int metadataRequestVersion;
        private bool editingWithoutPrimaryKey;
        private bool isConnected;

        public DatabaseBrowserForm(string connectionString)
        {
            InitializeComponent();
            this.connectionString = connectionString;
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
            Text = $"Oraclover {versionText}";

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
            tabTableView.SelectedIndexChanged += TabTableView_SelectedIndexChanged;
            tabTableView.DrawItem += TabTableView_DrawItem;
            FormClosing += DatabaseBrowserForm_FormClosing;
            ThemeManager.ProfileChanged += ApplyThemeProfile;
            Disposed += (_, _) => ThemeManager.ProfileChanged -= ApplyThemeProfile;
            UpdateTabHeaderFill();
            ApplyThemeProfile();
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
            newBrowserWindowItem.Click += (_, _) =>
            {
                DatabaseBrowserForm window = new DatabaseBrowserForm(connectionString);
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
            lblStatus.Text = isConnected ? "Connected" : "Disconnected";
        }

        private void ApplyThemeProfile()
        {
            ThemeManager.Apply(this, ThemeManager.CurrentProfile);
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

        private async void LstTables_SelectedIndexChanged(object? sender, EventArgs e)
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

            await LoadTableAsync(selectedTable);
        }

        private async Task LoadTableAsync(string tableName, bool preserveFilters = false)
        {
            string previousTextFilter = preserveFilters ? txtRowFilter.Text : "";
            string previousWhereText = preserveFilters ? txtWhereFilter.Text : "";
            string previousWhereFilter = preserveFilters ? appliedWhereFilter : "";
            string previousSort = preserveFilters ? appliedSort : "";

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

                    using (OracleConnection connection = new OracleConnection(connectionString))
                    {
                        connection.Open();

                        primaryKeyColumns = LoadPrimaryKeyColumns(connection, tableName);
                        foreignKeyColumns = LoadForeignKeyColumns(connection, tableName);
                        string selectQuery;
                        if (primaryKeyColumns.Count == 0)
                        {
                            rowIdColumnName =
                                $"ORACLOVER_ROWID_{Guid.NewGuid():N}".ToUpperInvariant();
                            selectQuery =
                                $"SELECT t.*, ROWIDTOCHAR(t.ROWID) AS {QuoteIdentifier(rowIdColumnName)} " +
                                $"FROM {QuoteIdentifier(tableName)} t";
                        }
                        else
                        {
                            selectQuery = $"SELECT * FROM {QuoteIdentifier(tableName)}";
                        }

                        using (OracleCommand command = new OracleCommand(selectQuery, connection))
                        using (OracleDataAdapter adapter = new OracleDataAdapter(command))
                        {
                            command.FetchSize = OracleFetchSizeBytes;
                            adapter.Fill(table);
                        }
                    }

                    return (
                        Table: table,
                        PrimaryKeyColumns: primaryKeyColumns,
                        ForeignKeyColumns: foreignKeyColumns,
                        RowIdColumnName: rowIdColumnName);
                });

                if (IsDisposed || Disposing) return;
                currentTableName = tableName;
                metadataRequestVersion++;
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
            string sort)
        {
            currentTable = table;
            appliedWhereFilter = whereFilter;
            appliedSort = sort;
            txtRowFilter.Text = textFilter;
            txtWhereFilter.Text = whereText;
            table.DefaultView.RowFilter = BuildCombinedRowFilter(
                table, textFilter, whereFilter);
            table.DefaultView.Sort = sort;
            gridRows.DataSource = table;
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

        private static List<string> LoadForeignKeyColumns(OracleConnection connection, string tableName)
        {
            List<string> columns = new List<string>();
            using OracleCommand command = new OracleCommand(
                "SELECT cc.COLUMN_NAME " +
                "FROM USER_CONSTRAINTS c " +
                "JOIN USER_CONS_COLUMNS cc ON cc.CONSTRAINT_NAME = c.CONSTRAINT_NAME " +
                "WHERE c.TABLE_NAME = :tableName AND c.CONSTRAINT_TYPE = 'R'",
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

        private void TabTableView_SelectedIndexChanged(object? sender, EventArgs e)
        {
            _ = LoadSelectedMetadataAsync();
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
                column.ReadOnly = isPrimaryKey ||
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

            currentTable.DefaultView.RowFilter = BuildCombinedRowFilter(
                currentTable, txtRowFilter.Text.Trim(), appliedWhereFilter);
            UpdateTableInfo();
        }

        private void BtnApplyWhere_Click(object? sender, EventArgs e)
        {
            if (currentTable == null) return;

            try
            {
                (string Filter, string Sort) expression =
                    ParseWhereAndOrder(txtWhereFilter.Text, currentTable);
                DataView view = currentTable.DefaultView;
                string previousFilter = view.RowFilter ?? "";
                string previousSort = view.Sort ?? "";
                try
                {
                    view.Sort = expression.Sort;
                    view.RowFilter = BuildCombinedRowFilter(
                        currentTable, txtRowFilter.Text.Trim(), expression.Filter);
                }
                catch
                {
                    view.RowFilter = previousFilter;
                    view.Sort = previousSort;
                    throw;
                }

                appliedWhereFilter = expression.Filter;
                appliedSort = expression.Sort;
                UpdateTableInfo();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Invalid filter or ordering expression: {ex.Message}", "Filter rows",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private static (string Filter, string Sort) ParseWhereAndOrder(
            string input,
            DataTable table)
        {
            string expression = input.Trim();
            if (expression.Length == 0) return ("", "");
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

            string sort = NormalizeOrderBy(orderBy, table);
            return (filter, sort);
        }

        private static string NormalizeOrderBy(string orderBy, DataTable table)
        {
            if (orderBy.Length == 0) return "";

            string[] terms = orderBy.Split(',');
            List<string> sortTerms = new List<string>(terms.Length);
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

                string escapedColumn = column.ColumnName
                    .Replace("\\", "\\\\", StringComparison.Ordinal)
                    .Replace("]", "\\]", StringComparison.Ordinal);
                sortTerms.Add($"[{escapedColumn}] {direction}");
            }

            return string.Join(", ", sortTerms);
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

        private string BuildCombinedRowFilter(
            DataTable table,
            string textFilter,
            string whereFilter)
        {
            List<string> expressions = new List<string>();
            string textExpression = BuildRowFilter(table, textFilter);
            if (textExpression.Length > 0) expressions.Add($"({textExpression})");
            if (whereFilter.Length > 0) expressions.Add($"({whereFilter})");
            return string.Join(" AND ", expressions);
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
                lblTableSummary.Text = "Select a table to inspect its data and metadata.";
                btnRefreshTable.Enabled = false;
                btnExportCsv.Enabled = false;
                btnApplyWhere.Enabled = false;
                return;
            }

            int columnCount = currentTable.Columns.Count -
                (currentRowIdColumnName == null ? 0 : 1);
            int visibleRows = currentTable.DefaultView.Count;
            int totalRows = currentTable.Rows.Count;
            string rowCount = visibleRows == totalRows
                ? $"{totalRows} rows"
                : $"{visibleRows} of {totalRows} rows";
            string editStatus = currentPrimaryKeyColumns.Count > 0
                ? ""
                : editingWithoutPrimaryKey
                    ? " (editing by ROWID; no primary key)"
                    : currentRowIdColumnName != null
                        ? " (read-only: no primary key; editing by ROWID is available)"
                        : " (read-only: no primary key or usable ROWID)";
            lblTableInfo.Text =
                $"{currentTableName} — {columnCount} columns, {rowCount}{editStatus}";
            bool changesPending = currentTable.GetChanges(DataRowState.Modified) != null;
            lblTableSummary.Text =
                $"Selected table: {currentTableName} | {columnCount} columns | {rowCount}" +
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

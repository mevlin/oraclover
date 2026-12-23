using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Threading;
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
        private const int BlobSqlChunkSize = 2000;
        private static readonly Dictionary<string, int> OracleCharacterSetCodePages =
            new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
            {
                ["AL32UTF8"] = 65001,
                ["UTF8"] = 65001,
                ["AL16UTF16"] = 1201,
                ["AL16UTF16LE"] = 1200,
                ["US7ASCII"] = 20127,
                ["WE8ISO8859P1"] = 28591,
                ["WE8ISO8859P15"] = 28605,
                ["WE8MSWIN1252"] = 1252,
                ["EE8ISO8859P2"] = 28592,
                ["EE8MSWIN1250"] = 1250,
                ["CL8ISO8859P5"] = 28595,
                ["CL8MSWIN1251"] = 1251,
                ["AR8ISO8859P6"] = 28596,
                ["AR8MSWIN1256"] = 1256,
                ["EL8ISO8859P7"] = 28597,
                ["EL8MSWIN1253"] = 1253,
                ["IW8ISO8859P8"] = 28598,
                ["IW8MSWIN1255"] = 1255,
                ["WE8ISO8859P9"] = 28599,
                ["TR8MSWIN1254"] = 1254,
                ["BLT8MSWIN1257"] = 1257,
                ["VN8MSWIN1258"] = 1258,
                ["TH8TISASCII"] = 874,
                ["JA16SJIS"] = 932,
                ["JA16SJISTILDE"] = 932,
                ["JA16EUC"] = 51932,
                ["KO16MSWIN949"] = 949,
                ["KO16KSC5601"] = 949,
                ["ZHS16GBK"] = 936,
                ["ZHS32GB18030"] = 54936,
                ["ZHT16MSWIN950"] = 950,
                ["ZHT16HKSCS"] = 950,
                ["ZHT32EUC"] = 51950,
                ["WE8PC850"] = 850,
                ["EE8PC852"] = 852,
                ["RU8PC866"] = 866,
                ["CL8KOI8R"] = 20866,
                ["CL8KOI8U"] = 21866
            };
        private sealed record SortTerm(string ColumnName, bool Descending);
        private sealed record BlobPreview(
            long Length,
            byte[] Bytes,
            bool IsText,
            string ContentType,
            string FileExtension,
            int? DetectedCodePage);
        private sealed record TextEncodingOption(int? CodePage, string DisplayName)
        {
            public override string ToString() => DisplayName;
        }
        private sealed record RowLocator(
            List<string> WhereClauses,
            List<OracleParameter> Parameters);
        private sealed record PendingBlobEdit(
            DataRow Row,
            string ColumnName,
            RowLocator Locator,
            byte[] Bytes);
        private sealed record TableListEntry(
            string TableName,
            long? EstimatedRowCount,
            long? AllocatedBytes,
            bool StatisticsLoaded);
        private sealed record TableStatistics(long? EstimatedRowCount, long AllocatedBytes);
        private sealed record LoadTiming(
            DateTimeOffset Timestamp,
            string Area,
            string Operation,
            long ElapsedMilliseconds,
            string Details);

        private sealed class ChangedRowsTracker : IDisposable
        {
            private readonly DataTable table;
            private readonly Action changesChanged;
            private readonly HashSet<DataRow> changedRows = new HashSet<DataRow>();

            public ChangedRowsTracker(DataTable table, Action changesChanged)
            {
                this.table = table;
                this.changesChanged = changesChanged;
                table.RowChanged += OnRowChanged;
                table.RowDeleted += OnRowChanged;
                table.TableCleared += OnTableCleared;
            }

            public bool HasChanges => changedRows.Count != 0;

            private void OnRowChanged(object? sender, DataRowChangeEventArgs e)
            {
                bool hadChanges = HasChanges;
                if (e.Row.RowState is DataRowState.Unchanged or DataRowState.Detached)
                {
                    changedRows.Remove(e.Row);
                }
                else
                {
                    changedRows.Add(e.Row);
                }
                if (hadChanges != HasChanges) changesChanged();
            }

            private void OnTableCleared(object? sender, DataTableClearEventArgs e)
            {
                bool hadChanges = HasChanges;
                changedRows.Clear();
                if (hadChanges) changesChanged();
            }

            public void Dispose()
            {
                table.RowChanged -= OnRowChanged;
                table.RowDeleted -= OnRowChanged;
                table.TableCleared -= OnTableCleared;
                changedRows.Clear();
            }
        }

        private readonly string connectionString;
        private readonly bool usesTcps;
        private readonly string connectionIdentity;
        private readonly Action openBrowserWindow;
        private readonly Action disconnectFromDatabase;
        private Font standardGridFont = null!;
        private Font? monospaceGridFont;
        private readonly List<TableListEntry> allTables = new List<TableListEntry>();
        private readonly List<PendingBlobEdit> pendingBlobEdits =
            new List<PendingBlobEdit>();
        private readonly List<SqlWorksheetForm> openWorksheets = new List<SqlWorksheetForm>();
        private readonly List<DatabaseObjectsForm> openObjectBrowsers =
            new List<DatabaseObjectsForm>();
        private readonly HashSet<string> loadedMetadata = new HashSet<string>();
        private readonly HashSet<string> loadingMetadata = new HashSet<string>();
        private readonly object loadTimingsLock = new object();
        private readonly List<LoadTiming> loadTimings = new List<LoadTiming>();
        private readonly System.Windows.Forms.Timer reconnectTimer =
            new System.Windows.Forms.Timer();
        private DataTable? currentTable;
        private ChangedRowsTracker? currentTableChanges;
        private string? currentTableName;
        private long? exactTableRowCount;
        private List<string> currentPrimaryKeyColumns = new List<string>();
        private List<string> currentUniqueKeyColumns = new List<string>();
        private HashSet<string> currentLargeObjectColumns =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private HashSet<string> currentBlobColumns =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private string? currentRowIdColumnName;
        private string appliedWhereFilter = "";
        private List<SortTerm> appliedSort = new List<SortTerm>();
        private int metadataRequestVersion;
        private int tableListRequestVersion;
        private bool editingWithoutPrimaryKey;
        private bool isConnected;
        private bool reconnectCheckInProgress;
        private bool userSelectedTextEncoding;
        private bool applyingDetectedTextEncoding;
        private bool hasMoreRows;
        private bool totalRowCountPending;
        private CancellationTokenSource? tableLoadCancellation;
        private Task? tableLoadCancellationCallbacks;
        private Panel gridLoadingPanel = null!;
        private ProgressBar gridLoadingProgress = null!;
        private Label gridLoadingLabel = null!;
        private Button btnCancelTableLoad = null!;
        private Label lblTextEncoding = null!;
        private ComboBox cmbTextEncoding = null!;
        private Color gridNullTextColor = SystemColors.GrayText;
        private Color stagedCellBackColor = Color.FromArgb(255, 248, 205);
        private long gridPaintTimingStarted;
        private long gridPaintElapsedTicks;
        private bool waitingForGridPaint;
        private bool monospaceGridEnabled;
        private bool actionButtonsUpdateQueued;
        private string? cellFormattingTableName;
        private long cellFormattingCount;
        private long cellFormattingElapsedTicks;

        public DatabaseBrowserForm(
            string connectionString,
            bool usesTcps,
            string connectionIdentity,
            Action openBrowserWindow,
            Action disconnectFromDatabase)
        {
            InitializeComponent();
            InitializeGridLoadingOverlay();
            InitializeTextEncodingSelector();
            this.connectionString = connectionString;
            this.usesTcps = usesTcps;
            this.connectionIdentity = connectionIdentity;
            this.openBrowserWindow = openBrowserWindow;
            this.disconnectFromDatabase = disconnectFromDatabase;
            lstTables.DrawMode = DrawMode.OwnerDrawFixed;
            lstTables.DrawItem += LstTables_DrawItem;
            lblTableSummary.Text = $"Connected as {connectionIdentity}";
            InitializeCellContextMenu();
            InitializeDiagnosticsMenu();
            tableToolbar.SizeChanged += (_, _) => LayoutTableToolbar();
            LayoutTableToolbar();
            ShowIcon = true;
            splitBrowser.Panel2.Resize += (_, _) => UpdateTabHeaderFill();
            SizeChanged += (_, _) => LayoutMainHeader();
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

            lstTables.SelectedIndexChanged += LstTables_SelectedIndexChanged;
            btnAddRow.Click += BtnAddRow_Click;
            btnDeleteRow.Click += BtnDeleteRow_Click;
            btnCommit.Click += BtnCommit_Click;
            btnRollback.Click += BtnRollback_Click;
            btnEnableEditing.Click += BtnEnableEditing_Click;
            btnRefreshTable.Click += BtnRefreshTable_Click;
            btnExportCsv.Click += BtnExportCsv_Click;
            btnApplyWhere.Click += BtnApplyWhere_Click;
            btnLoadAllRows.Click += BtnLoadAllRows_Click;
            txtRowFilter.TextChanged += TxtRowFilter_TextChanged;
            gridRows.CellValueChanged += GridRows_CellValueChanged;
            gridRows.CellFormatting += GridRows_CellFormatting;
            gridRows.Paint += GridRows_Paint;
            gridRows.SelectionChanged += (_, _) => UpdateActionButtons();
            gridRows.ColumnHeaderMouseClick += GridRows_ColumnHeaderMouseClick;
            tabTableView.SelectedIndexChanged += TabTableView_SelectedIndexChanged;
            tabTableView.DrawItem += TabTableView_DrawItem;
            VisibleChanged += (_, _) => UpdateGridPaintTimingState();
            Resize += (_, _) => UpdateGridPaintTimingState();
            FormClosing += DatabaseBrowserForm_FormClosing;
            FormClosed += (_, _) =>
            {
                reconnectTimer.Stop();
                reconnectTimer.Dispose();
            };
            ThemeManager.ProfileChanged += ApplyThemeProfile;
            Disposed += (_, _) =>
            {
                RequestTableLoadCancellation();
                currentTableChanges?.Dispose();
                ThemeManager.ProfileChanged -= ApplyThemeProfile;
                monospaceGridFont?.Dispose();
            };
            reconnectTimer.Interval = 5000;
            reconnectTimer.Tick += ReconnectTimer_Tick;
            UpdateTabHeaderFill();
            ApplyThemeProfile();
            LayoutMainHeader();
            reconnectTimer.Start();
            if (isConnected)
            {
                _ = DetectDatabaseCharacterSetAsync();
                _ = LoadTablesAsync();
            }
        }

        private void InitializeTextEncodingSelector()
        {
            lblTextEncoding = new Label
            {
                AutoSize = false,
                Text = "Text encoding:",
                TextAlign = ContentAlignment.MiddleRight
            };
            cmbTextEncoding = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                DropDownWidth = 350,
                Width = 170
            };
            cmbTextEncoding.Items.Add(new TextEncodingOption(null, "Auto-detect"));

            EncodingInfo[] encodingInfos = Encoding.GetEncodings();
            Array.Sort(
                encodingInfos,
                (left, right) => StringComparer.CurrentCultureIgnoreCase.Compare(
                    left.DisplayName, right.DisplayName));
            foreach (EncodingInfo encodingInfo in encodingInfos)
            {
                cmbTextEncoding.Items.Add(new TextEncodingOption(
                    encodingInfo.CodePage,
                    $"{encodingInfo.DisplayName} ({encodingInfo.CodePage})"));
            }

            cmbTextEncoding.SelectedIndex = 0;
            cmbTextEncoding.SelectedIndexChanged += (_, _) =>
            {
                if (applyingDetectedTextEncoding) return;

                userSelectedTextEncoding = true;
                lblTextEncoding.Text = "Text encoding:";
            };
            Controls.Add(lblTextEncoding);
            Controls.Add(cmbTextEncoding);
            cmbTextEncoding.BringToFront();
            lblTextEncoding.BringToFront();
        }

        private async Task DetectDatabaseCharacterSetAsync()
        {
            try
            {
                string characterSet = await Task.Run(() =>
                {
                    using OracleConnection connection =
                        new OracleConnection(connectionString);
                    connection.Open();
                    using OracleCommand command = new OracleCommand(
                        "SELECT VALUE FROM NLS_DATABASE_PARAMETERS " +
                        "WHERE PARAMETER = 'NLS_CHARACTERSET'",
                        connection);
                    object? value = command.ExecuteScalar();
                    return Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim()
                        ?? throw new InvalidOperationException(
                            "Oracle returned no NLS_CHARACTERSET value.");
                });

                if (IsDisposed || Disposing || userSelectedTextEncoding) return;

                if (!OracleCharacterSetCodePages.TryGetValue(
                    characterSet, out int codePage))
                {
                    AppErrorLog.WriteInformation(
                        $"Oracle database character set '{characterSet}' has no known " +
                        "Windows/.NET code-page mapping. Text encoding remains on Auto-detect.");
                    lblTextEncoding.Text = "Text encoding:";
                    return;
                }

                for (int i = 0; i < cmbTextEncoding.Items.Count; i++)
                {
                    if (cmbTextEncoding.Items[i] is not TextEncodingOption option ||
                        option.CodePage != codePage)
                    {
                        continue;
                    }

                    TextEncodingOption databaseOption = option with
                    {
                        DisplayName =
                            $"{option.DisplayName} — Oracle {characterSet}"
                    };
                    applyingDetectedTextEncoding = true;
                    cmbTextEncoding.Items[i] = databaseOption;
                    cmbTextEncoding.SelectedIndex = i;
                    applyingDetectedTextEncoding = false;
                    lblTextEncoding.Text = "Database charset:";
                    AppErrorLog.WriteInformation(
                        $"Detected Oracle database character set '{characterSet}'; " +
                        $"selected .NET code page {codePage}.");
                    return;
                }

                throw new InvalidOperationException(
                    $"The .NET encoding for Oracle character set '{characterSet}' " +
                    $"(code page {codePage}) is not installed.");
            }
            catch (Exception ex)
            {
                applyingDetectedTextEncoding = false;
                if (IsDisposed || Disposing) return;

                AppErrorLog.Write(
                    ex, "Detecting Oracle database character set");
                if (!userSelectedTextEncoding)
                {
                    lblTextEncoding.Text = "Text encoding:";
                }
            }
        }

        private void LayoutMainHeader()
        {
            if (lblTextEncoding == null || cmbTextEncoding == null) return;

            const int rightMargin = 10;
            const int labelWidth = 118;
            const int gap = 6;
            int comboWidth = cmbTextEncoding.Width;
            int comboLeft = ClientSize.Width - rightMargin - comboWidth;
            int labelLeft = comboLeft - gap - labelWidth;
            cmbTextEncoding.Location = new Point(comboLeft, 32);
            cmbTextEncoding.Height = 23;
            lblTextEncoding.Bounds = new Rectangle(labelLeft, 30, labelWidth, 28);
            lblTableSummary.Width = Math.Max(120, labelLeft - lblTableSummary.Left - gap);
        }

        private void InitializeGridLoadingOverlay()
        {
            gridLoadingPanel = new Panel
            {
                BackColor = ThemeManager.ParseColor(ThemeManager.CurrentProfile.Surface),
                Visible = false
            };
            gridLoadingLabel = new Label
            {
                AutoSize = false,
                Text = "Loading rows...",
                TextAlign = ContentAlignment.MiddleCenter
            };
            gridLoadingProgress = new ProgressBar
            {
                MarqueeAnimationSpeed = 30,
                Style = ProgressBarStyle.Marquee
            };
            btnCancelTableLoad = new Button
            {
                Text = "Cancel loading",
                UseVisualStyleBackColor = true
            };
            btnCancelTableLoad.Click += (_, _) => CancelTableLoad();
            gridLoadingPanel.Controls.Add(gridLoadingLabel);
            gridLoadingPanel.Controls.Add(gridLoadingProgress);
            gridLoadingPanel.Controls.Add(btnCancelTableLoad);
            tabData.Controls.Add(gridLoadingPanel);
            gridLoadingPanel.BringToFront();
            gridRows.SizeChanged += (_, _) => LayoutGridLoadingOverlay();
            tabData.SizeChanged += (_, _) => LayoutGridLoadingOverlay();
            LayoutGridLoadingOverlay();
        }

        private void LayoutGridLoadingOverlay()
        {
            if (gridLoadingPanel == null) return;

            gridLoadingPanel.Bounds = gridRows.Bounds;
            int centerX = gridLoadingPanel.ClientSize.Width / 2;
            int centerY = gridLoadingPanel.ClientSize.Height / 2;
            int labelWidth = Math.Min(280, Math.Max(0, gridLoadingPanel.ClientSize.Width - 16));
            gridLoadingLabel.Bounds = new Rectangle(
                centerX - labelWidth / 2, centerY - 30, labelWidth, 24);
            gridLoadingProgress.Bounds = new Rectangle(
                centerX - 90, centerY + 2, 180, 12);
            btnCancelTableLoad.Bounds = new Rectangle(
                centerX - 65, centerY + 26, 130, 30);
        }

        private void CancelTableLoad()
        {
            if (tableLoadCancellation == null ||
                tableLoadCancellation.IsCancellationRequested) return;

            btnCancelTableLoad.Enabled = false;
            gridLoadingLabel.Text = "Cancelling load...";
            RequestTableLoadCancellation();
        }

        private void RequestTableLoadCancellation()
        {
            if (tableLoadCancellation == null ||
                tableLoadCancellation.IsCancellationRequested) return;

            tableLoadCancellationCallbacks = tableLoadCancellation.CancelAsync();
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
                if (currentBlobColumns.Contains(columnName))
                {
                    if (owningRow.DataBoundItem is not DataRowView rowView)
                    {
                        throw new InvalidOperationException(
                            "The selected grid row is not bound to a database row.");
                    }

                    DataRow row = rowView.Row;
                    RowLocator locator = BuildRowLocator(tableName, row);
                    UseWaitCursor = true;
                    try
                    {
                        PendingBlobEdit? pendingEdit =
                            FindPendingBlobEdit(row, columnName);
                        BlobPreview blobContents = pendingEdit == null
                            ? await LoadBlobContentsAsync(tableName, columnName, locator)
                            : CreateBlobContents(pendingEdit.Bytes);
                        ShowBlobContentsWindow(
                            tableName, columnName, row, locator, blobContents);
                    }
                    finally
                    {
                        UseWaitCursor = false;
                    }
                    return;
                }

                string contents;
                if (currentLargeObjectColumns.Contains(columnName) ||
                    value is OracleClob or OracleBlob)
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
                AppErrorLog.Write(
                    ex,
                    $"Opening cell contents: {tableName}.{columnName}");
                MessageBox.Show(
                    $"Unable to open the cell contents: {ex.Message}" +
                        $"{Environment.NewLine}{Environment.NewLine}" +
                        $"Diagnostic details: {AppErrorLog.LogFilePath}",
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
            RowLocator locator = BuildRowLocator(tableName, row);

            return await Task.Run(() =>
            {
                using OracleConnection connection = new OracleConnection(connectionString);
                connection.Open();
                using OracleCommand command = new OracleCommand(
                    $"SELECT {QuoteIdentifier(columnName)} FROM {QuoteIdentifier(tableName)} " +
                    $"WHERE {string.Join(" AND ", locator.WhereClauses)}",
                    connection);
                command.BindByName = true;
                command.Parameters.AddRange(CloneOracleParameters(locator.Parameters));
                return FormatCellContents(command.ExecuteScalar());
            });
        }

        private RowLocator BuildRowLocator(string tableName, DataRow row)
        {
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
                parameters.Add(new OracleParameter(parameterName, OracleDbType.Varchar2)
                {
                    Value = row[currentRowIdColumnName, DataRowVersion.Original]
                });
            }

            return new RowLocator(whereClauses, parameters);
        }

        private PendingBlobEdit? FindPendingBlobEdit(DataRow row, string columnName)
        {
            foreach (PendingBlobEdit edit in pendingBlobEdits)
            {
                if (ReferenceEquals(edit.Row, row) &&
                    string.Equals(
                        edit.ColumnName, columnName, StringComparison.OrdinalIgnoreCase))
                {
                    return edit;
                }
            }

            return null;
        }

        private void StageBlobEdit(
            DataRow row,
            string columnName,
            RowLocator locator,
            byte[] bytes)
        {
            PendingBlobEdit? existing = FindPendingBlobEdit(row, columnName);
            PendingBlobEdit staged = new PendingBlobEdit(
                row, columnName, locator, bytes);
            if (existing == null)
            {
                pendingBlobEdits.Add(staged);
            }
            else
            {
                pendingBlobEdits[pendingBlobEdits.IndexOf(existing)] = staged;
            }
        }

        private static OracleParameter[] CloneOracleParameters(
            IReadOnlyList<OracleParameter> parameters)
        {
            OracleParameter[] copies = new OracleParameter[parameters.Count];
            for (int i = 0; i < parameters.Count; i++)
            {
                OracleParameter parameter = parameters[i];
                copies[i] = new OracleParameter(
                    parameter.ParameterName, parameter.OracleDbType)
                {
                    Direction = parameter.Direction,
                    Size = parameter.Size,
                    Value = parameter.Value
                };
            }

            return copies;
        }

        private async Task<BlobPreview> LoadBlobContentsAsync(
            string tableName,
            string columnName,
            RowLocator locator)
        {
            return await Task.Run(() =>
            {
                using OracleConnection connection = new OracleConnection(connectionString);
                connection.Open();
                using OracleCommand lengthCommand = new OracleCommand(
                    $"SELECT DBMS_LOB.GETLENGTH({QuoteIdentifier(columnName)}) " +
                    $"FROM {QuoteIdentifier(tableName)} " +
                    $"WHERE {string.Join(" AND ", locator.WhereClauses)}",
                    connection);
                lengthCommand.BindByName = true;
                lengthCommand.Parameters.AddRange(
                    CloneOracleParameters(locator.Parameters));
                object? lengthValue = lengthCommand.ExecuteScalar();
                if (lengthValue == null || lengthValue == DBNull.Value)
                {
                    return CreateBlobContents(Array.Empty<byte>());
                }

                long blobLength = Convert.ToInt64(
                    lengthValue, CultureInfo.InvariantCulture);
                if (blobLength > int.MaxValue)
                {
                    throw new InvalidOperationException(
                        $"This BLOB is {blobLength:N0} bytes and is too large to display " +
                        "in the contents window.");
                }

                byte[] blobBytes = new byte[(int)blobLength];
                if (blobBytes.Length == 0)
                {
                    return CreateBlobContents(blobBytes);
                }

                string quotedColumn = QuoteIdentifier(columnName);
                string whereClause = string.Join(" AND ", locator.WhereClauses);
                using OracleCommand chunkCommand = new OracleCommand(
                    $"SELECT RAWTOHEX(DBMS_LOB.SUBSTR({quotedColumn}, " +
                    $"{BlobSqlChunkSize}, :lobOffset)) " +
                    $"FROM {QuoteIdentifier(tableName)} WHERE {whereClause}",
                    connection);
                chunkCommand.BindByName = true;
                chunkCommand.Parameters.AddRange(
                    CloneOracleParameters(locator.Parameters));
                OracleParameter offsetParameter = chunkCommand.Parameters.Add(
                    "lobOffset", OracleDbType.Int64);

                int bytesRead = 0;
                while (bytesRead < blobBytes.Length)
                {
                    long offset = bytesRead + 1L;
                    offsetParameter.Value = offset;
                    using OracleDataReader reader =
                        chunkCommand.ExecuteReader(
                            System.Data.CommandBehavior.SequentialAccess);
                    if (!reader.Read() || reader.IsDBNull(0))
                    {
                        throw new IOException(
                            $"The BLOB ended unexpectedly after {bytesRead:N0} bytes.");
                    }

                    byte[] chunk = Convert.FromHexString(reader.GetString(0));
                    int expectedChunkSize = Math.Min(
                        blobBytes.Length - bytesRead, BlobSqlChunkSize);
                    if (chunk.Length != expectedChunkSize)
                    {
                        throw new IOException(
                            $"Expected {expectedChunkSize:N0} BLOB bytes at offset " +
                            $"{offset:N0}, but received {chunk.Length:N0}.");
                    }

                    Buffer.BlockCopy(chunk, 0, blobBytes, bytesRead, chunk.Length);
                    bytesRead += chunk.Length;
                }

                return CreateBlobContents(blobBytes);
            });
        }

        private static BlobPreview CreateBlobContents(byte[] bytes)
        {
            if (bytes.Length == 0)
            {
                return new BlobPreview(0, bytes, true, "Empty BLOB", "bin", 65001);
            }

            (string ContentType, string FileExtension)? binaryType =
                DetectBinaryType(bytes);
            if (binaryType.HasValue)
            {
                return new BlobPreview(
                    bytes.LongLength,
                    bytes,
                    false,
                    binaryType.Value.ContentType,
                    binaryType.Value.FileExtension,
                    null);
            }

            if (TryDecodeText(
                bytes, out string text, out string encodingName, out int codePage))
            {
                string contentType = DetectTextType(text);
                string extension = contentType switch
                {
                    "XML" => "xml",
                    "HTML" => "html",
                    "JSON" => "json",
                    "RTF" => "rtf",
                    _ => "txt"
                };
                return new BlobPreview(
                    bytes.LongLength,
                    bytes,
                    true,
                    $"{contentType} ({encodingName})",
                    extension,
                    codePage);
            }

            return new BlobPreview(
                bytes.LongLength,
                bytes,
                false,
                "Binary / unknown",
                "bin",
                null);
        }

        private static string DecodeBlobText(byte[] bytes, int codePage)
        {
            Encoding encoding = Encoding.GetEncoding(
                codePage,
                EncoderFallback.ReplacementFallback,
                DecoderFallback.ReplacementFallback);
            int startIndex = GetEncodingPreambleLength(bytes, codePage);
            return encoding.GetString(bytes, startIndex, bytes.Length - startIndex);
        }

        private int GetSelectedBlobTextCodePage(BlobPreview preview)
        {
            if (cmbTextEncoding.SelectedItem is TextEncodingOption option &&
                option.CodePage.HasValue)
            {
                return option.CodePage.Value;
            }

            return preview.DetectedCodePage ?? 65001;
        }

        private static int GetEncodingPreambleLength(byte[] bytes, int codePage)
        {
            if (codePage == 65001 &&
                bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            {
                return 3;
            }
            if (codePage == 1200 &&
                bytes.AsSpan().StartsWith(new byte[] { 0xFF, 0xFE }))
            {
                return 2;
            }
            if (codePage == 1201 &&
                bytes.AsSpan().StartsWith(new byte[] { 0xFE, 0xFF }))
            {
                return 2;
            }

            return 0;
        }

        private static (string ContentType, string FileExtension)? DetectBinaryType(
            byte[] bytes)
        {
            if (bytes.AsSpan().StartsWith("%PDF-"u8))
            {
                return ("PDF", "pdf");
            }
            if (bytes.AsSpan().StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
            {
                return ("PNG image", "png");
            }
            if (bytes.AsSpan().StartsWith(new byte[] { 0xFF, 0xD8, 0xFF }))
            {
                return ("JPEG image", "jpg");
            }
            if (bytes.AsSpan().StartsWith("GIF87a"u8) ||
                bytes.AsSpan().StartsWith("GIF89a"u8))
            {
                return ("GIF image", "gif");
            }
            if (bytes.AsSpan().StartsWith(new byte[] { 0x50, 0x4B, 0x03, 0x04 }))
            {
                return ("ZIP archive", "zip");
            }
            if (bytes.AsSpan().StartsWith(new byte[] { 0x1F, 0x8B }))
            {
                return ("GZIP archive", "gz");
            }
            if (bytes.AsSpan().StartsWith(new byte[] { 0x49, 0x49, 0x2A, 0x00 }) ||
                bytes.AsSpan().StartsWith(new byte[] { 0x4D, 0x4D, 0x00, 0x2A }))
            {
                return ("TIFF image", "tiff");
            }
            return null;
        }

        private static bool TryDecodeText(
            byte[] bytes,
            out string text,
            out string encodingName,
            out int codePage)
        {
            text = "";
            encodingName = "";
            codePage = 65001;
            if (bytes.Length == 0) return false;

            Encoding encoding;
            int startIndex;
            if (bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }))
            {
                encoding = new UTF8Encoding(
                    encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
                startIndex = 3;
                encodingName = "UTF-8";
                codePage = encoding.CodePage;
            }
            else if (bytes.AsSpan().StartsWith(new byte[] { 0xFF, 0xFE }))
            {
                encoding = new UnicodeEncoding(
                    bigEndian: false, byteOrderMark: true, throwOnInvalidBytes: true);
                startIndex = 2;
                encodingName = "UTF-16 LE";
                codePage = encoding.CodePage;
            }
            else if (bytes.AsSpan().StartsWith(new byte[] { 0xFE, 0xFF }))
            {
                encoding = new UnicodeEncoding(
                    bigEndian: true, byteOrderMark: true, throwOnInvalidBytes: true);
                startIndex = 2;
                encodingName = "UTF-16 BE";
                codePage = encoding.CodePage;
            }
            else
            {
                encoding = new UTF8Encoding(
                    encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
                startIndex = 0;
                encodingName = "UTF-8";
                codePage = encoding.CodePage;
            }

            int byteLength = bytes.Length - startIndex;
            for (int trim = 0; trim <= 3 && trim <= byteLength; trim++)
            {
                try
                {
                    string decoded = encoding.GetString(
                        bytes, startIndex, byteLength - trim);
                    if (!IsMostlyPrintableText(decoded)) return false;

                    text = decoded;
                    return true;
                }
                catch (DecoderFallbackException)
                {
                }
            }

            return false;
        }

        private static bool IsMostlyPrintableText(string text)
        {
            if (text.Length == 0) return false;

            foreach (char character in text)
            {
                if (char.IsControl(character) &&
                    character is not '\r' and not '\n' and not '\t' and not '\f')
                {
                    return false;
                }
            }

            return true;
        }

        private static string DetectTextType(string text)
        {
            string trimmed = text.TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
            if (trimmed.StartsWith("<!doctype html", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("<html", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Contains("<html", StringComparison.OrdinalIgnoreCase))
            {
                return "HTML";
            }
            if (trimmed.StartsWith("{\\rtf", StringComparison.OrdinalIgnoreCase))
            {
                return "RTF";
            }
            if (trimmed.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) ||
                (trimmed.StartsWith('<') && trimmed.IndexOf('>') > 1))
            {
                return "XML";
            }
            if (trimmed.StartsWith('{') || trimmed.StartsWith('['))
            {
                return "JSON or text";
            }

            return "Text";
        }

        private void ShowBlobContentsWindow(
            string tableName,
            string columnName,
            DataRow row,
            RowLocator locator,
            BlobPreview preview)
        {
            bool canEdit = currentTable != null &&
                ReferenceEquals(row.Table, currentTable) &&
                string.Equals(currentTableName, tableName, StringComparison.Ordinal) &&
                !gridRows.ReadOnly;
            BlobPreview workingPreview = preview;
            bool hasUnstagedChanges = false;
            bool updatingContentText = false;
            bool suppressViewChange = false;
            bool activeBase64View = !preview.IsText;
            Form contentsWindow = new Form
            {
                FormBorderStyle = FormBorderStyle.Sizable,
                MaximizeBox = true,
                MinimizeBox = false,
                MinimumSize = new Size(480, 320),
                Size = new Size(900, 600),
                StartPosition = FormStartPosition.CenterParent,
                Text = $"{tableName}.{columnName} - BLOB contents"
            };
            Label sizeLabel = new Label
            {
                Dock = DockStyle.Top,
                Height = 30,
                Padding = new Padding(8, 0, 0, 0),
                Text = $"BLOB size: {preview.Length:N0} bytes | Detected: {preview.ContentType}",
                TextAlign = ContentAlignment.MiddleLeft
            };
            FlowLayoutPanel viewOptions = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 36,
                Padding = new Padding(6, 2, 0, 2),
                WrapContents = false
            };
            RadioButton textViewButton = new RadioButton
            {
                Appearance = Appearance.Button,
                AutoSize = true,
                Checked = preview.IsText,
                Text = canEdit ? "Text (editable)" : "Text"
            };
            RadioButton base64ViewButton = new RadioButton
            {
                Appearance = Appearance.Button,
                AutoSize = true,
                Checked = !preview.IsText,
                Text = canEdit ? "Base64 (editable)" : "Base64"
            };
            viewOptions.Controls.Add(textViewButton);
            viewOptions.Controls.Add(base64ViewButton);
            TextBox contentTextBox = new TextBox
            {
                AcceptsReturn = true,
                AcceptsTab = true,
                Dock = DockStyle.Fill,
                Font = new Font(FontFamily.GenericMonospace, 9F),
                MaxLength = int.MaxValue,
                Multiline = true,
                ReadOnly = !canEdit,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Text = preview.IsText
                    ? "Converting BLOB to text..."
                    : "Preparing Base64 view..."
            };
            Button saveButton = new Button
            {
                AutoSize = true,
                Text = "Save BLOB..."
            };
            Button importButton = new Button
            {
                AutoSize = true,
                Enabled = canEdit,
                Text = "Import file..."
            };
            Button stageButton = new Button
            {
                AutoSize = true,
                Enabled = false,
                Text = "Stage changes"
            };
            FlowLayoutPanel actionButtons = new FlowLayoutPanel
            {
                AutoSize = false,
                Dock = DockStyle.Bottom,
                Height = 40,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(6, 4, 6, 2),
                WrapContents = false
            };
            actionButtons.Controls.Add(saveButton);
            if (canEdit)
            {
                actionButtons.Controls.Add(stageButton);
                actionButtons.Controls.Add(importButton);
            }
            async Task DisplayContentsAsync(bool showBase64)
            {
                base64ViewButton.Enabled = false;
                textViewButton.Enabled = false;
                contentTextBox.ReadOnly = !canEdit;
                updatingContentText = true;
                contentTextBox.Text = showBase64
                    ? "Converting BLOB to Base64..."
                    : "Converting BLOB to text...";
                updatingContentText = false;
                try
                {
                    int codePage = GetSelectedBlobTextCodePage(workingPreview);
                    string contents = await Task.Run(() => showBase64
                        ? Convert.ToBase64String(workingPreview.Bytes)
                        : DecodeBlobText(workingPreview.Bytes, codePage));
                    bool stillSelected = showBase64
                        ? base64ViewButton.Checked
                        : textViewButton.Checked;
                    if (!contentsWindow.IsDisposed && stillSelected)
                    {
                        updatingContentText = true;
                        contentTextBox.Text = contents;
                        updatingContentText = false;
                    }
                }
                catch (Exception ex)
                {
                    updatingContentText = false;
                    AppErrorLog.Write(
                        ex,
                        $"Converting BLOB to {(showBase64 ? "Base64" : "text")}: " +
                            $"{tableName}.{columnName}");
                    MessageBox.Show(
                        contentsWindow,
                        $"Unable to convert the BLOB: {ex.Message}" +
                            $"{Environment.NewLine}{Environment.NewLine}" +
                            $"Diagnostic details: {AppErrorLog.LogFilePath}",
                        "BLOB conversion failed",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
                finally
                {
                    if (!contentsWindow.IsDisposed)
                    {
                        base64ViewButton.Enabled = true;
                        textViewButton.Enabled = true;
                    }
                }
            }

            textViewButton.CheckedChanged += async (_, _) =>
            {
                if (!suppressViewChange && textViewButton.Checked)
                {
                    if (hasUnstagedChanges)
                    {
                        base64ViewButton.Checked = activeBase64View;
                        textViewButton.Checked = !activeBase64View;
                        return;
                    }
                    activeBase64View = false;
                    await DisplayContentsAsync(showBase64: false);
                }
            };
            base64ViewButton.CheckedChanged += async (_, _) =>
            {
                if (!suppressViewChange && base64ViewButton.Checked)
                {
                    if (hasUnstagedChanges)
                    {
                        textViewButton.Checked = !activeBase64View;
                        base64ViewButton.Checked = activeBase64View;
                        return;
                    }
                    activeBase64View = true;
                    await DisplayContentsAsync(showBase64: true);
                }
            };
            contentTextBox.TextChanged += (_, _) =>
            {
                if (updatingContentText || !contentTextBox.Enabled ||
                    contentTextBox.ReadOnly)
                {
                    return;
                }

                hasUnstagedChanges = true;
                stageButton.Enabled = true;
                saveButton.Enabled = false;
            };
            EventHandler encodingChanged = async (_, _) =>
            {
                if (!contentsWindow.IsDisposed &&
                    !hasUnstagedChanges &&
                    textViewButton.Checked)
                {
                    await DisplayContentsAsync(showBase64: false);
                }
            };
            cmbTextEncoding.SelectedIndexChanged += encodingChanged;
            contentsWindow.FormClosed += (_, _) =>
                cmbTextEncoding.SelectedIndexChanged -= encodingChanged;
            importButton.Click += async (_, _) =>
            {
                if (hasUnstagedChanges &&
                    MessageBox.Show(
                        contentsWindow,
                        "Importing a file will replace the current unstaged BLOB changes. Continue?",
                        "Replace unstaged changes",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    return;
                }

                using OpenFileDialog dialog = new OpenFileDialog
                {
                    CheckFileExists = true,
                    Multiselect = false,
                    Title = "Import file into BLOB"
                };
                if (dialog.ShowDialog(contentsWindow) != DialogResult.OK) return;

                importButton.Enabled = false;
                stageButton.Enabled = false;
                try
                {
                    byte[] importedBytes = await File.ReadAllBytesAsync(dialog.FileName);
                    workingPreview = CreateBlobContents(importedBytes);
                    sizeLabel.Text =
                        $"BLOB size: {workingPreview.Length:N0} bytes | " +
                        $"Detected: {workingPreview.ContentType} | " +
                        $"Imported: {Path.GetFileName(dialog.FileName)}";
                    hasUnstagedChanges = false;
                    activeBase64View = !workingPreview.IsText;
                    suppressViewChange = true;
                    if (workingPreview.IsText)
                    {
                        textViewButton.Checked = true;
                    }
                    else
                    {
                        base64ViewButton.Checked = true;
                    }
                    suppressViewChange = false;
                    await DisplayContentsAsync(activeBase64View);
                    hasUnstagedChanges = true;
                    stageButton.Enabled = true;
                    saveButton.Enabled = true;
                }
                catch (Exception ex)
                {
                    suppressViewChange = false;
                    AppErrorLog.Write(
                        ex, $"Importing file into BLOB: {tableName}.{columnName}");
                    MessageBox.Show(
                        contentsWindow,
                        $"Unable to import the file: {ex.Message}",
                        "BLOB import failed",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
                finally
                {
                    if (!contentsWindow.IsDisposed)
                    {
                        importButton.Enabled = canEdit;
                        stageButton.Enabled = canEdit && hasUnstagedChanges;
                    }
                }
            };
            stageButton.Click += (_, _) =>
            {
                try
                {
                    if (!ReferenceEquals(currentTable, row.Table) ||
                        !string.Equals(
                            currentTableName, tableName, StringComparison.Ordinal) ||
                        gridRows.ReadOnly)
                    {
                        throw new InvalidOperationException(
                            "Editing is no longer enabled for this table. Reopen the BLOB " +
                            "contents after enabling table editing.");
                    }

                    byte[] bytesToStage = workingPreview.Bytes;
                    if (textViewButton.Checked)
                    {
                        int codePage = GetSelectedBlobTextCodePage(workingPreview);
                        Encoding encoding = Encoding.GetEncoding(
                            codePage,
                            EncoderFallback.ExceptionFallback,
                            DecoderFallback.ExceptionFallback);
                        byte[] textBytes = encoding.GetBytes(contentTextBox.Text);
                        int preambleLength =
                            GetEncodingPreambleLength(workingPreview.Bytes, codePage);
                        if (preambleLength > 0)
                        {
                            bytesToStage = new byte[preambleLength + textBytes.Length];
                            Buffer.BlockCopy(
                                workingPreview.Bytes, 0,
                                bytesToStage, 0, preambleLength);
                            Buffer.BlockCopy(
                                textBytes, 0,
                                bytesToStage, preambleLength, textBytes.Length);
                        }
                        else
                        {
                            bytesToStage = textBytes;
                        }
                    }
                    else
                    {
                        bytesToStage = Convert.FromBase64String(contentTextBox.Text);
                    }

                    StageBlobEdit(row, columnName, locator, bytesToStage);
                    workingPreview = CreateBlobContents(bytesToStage);
                    hasUnstagedChanges = false;
                    stageButton.Enabled = false;
                    saveButton.Enabled = true;
                    sizeLabel.Text =
                        $"BLOB size: {workingPreview.Length:N0} bytes | " +
                        $"Detected: {workingPreview.ContentType} | Changes staged";
                    UpdateActionButtons();
                    MessageBox.Show(
                        contentsWindow,
                        "BLOB changes are staged. Select Commit to save them to the database.",
                        "BLOB changes staged",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    AppErrorLog.Write(
                        ex, $"Staging BLOB changes: {tableName}.{columnName}");
                    MessageBox.Show(
                        contentsWindow,
                        $"Unable to stage the BLOB changes: {ex.Message}",
                        "BLOB edit failed",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            };
            contentsWindow.FormClosing += (_, e) =>
            {
                if (hasUnstagedChanges &&
                    MessageBox.Show(
                        contentsWindow,
                        "Discard the unstaged BLOB changes?",
                        "Unstaged BLOB changes",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                {
                    e.Cancel = true;
                }
            };
            saveButton.Click += async (_, _) =>
            {
                using SaveFileDialog dialog = new SaveFileDialog
                {
                    AddExtension = true,
                    DefaultExt = workingPreview.FileExtension,
                    FileName = $"{tableName}_{columnName}.{workingPreview.FileExtension}",
                    Filter = $"{workingPreview.ContentType} (*.{workingPreview.FileExtension})|*.{workingPreview.FileExtension}|All files (*.*)|*.*",
                    OverwritePrompt = true
                };
                if (dialog.ShowDialog(contentsWindow) != DialogResult.OK) return;

                saveButton.Enabled = false;
                try
                {
                    await File.WriteAllBytesAsync(
                        dialog.FileName, workingPreview.Bytes);
                    MessageBox.Show(
                        contentsWindow,
                        "The BLOB was saved successfully.",
                        "BLOB saved",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    AppErrorLog.Write(
                        ex, $"Saving BLOB: {tableName}.{columnName}");
                    MessageBox.Show(
                        contentsWindow,
                        $"Unable to save the BLOB: {ex.Message}" +
                            $"{Environment.NewLine}{Environment.NewLine}" +
                            $"Diagnostic details: {AppErrorLog.LogFilePath}",
                        "BLOB save failed",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
                finally
                {
                    if (!contentsWindow.IsDisposed) saveButton.Enabled = true;
                }
            };

            contentsWindow.Controls.Add(contentTextBox);
            contentsWindow.Controls.Add(viewOptions);
            contentsWindow.Controls.Add(sizeLabel);
            contentsWindow.Controls.Add(actionButtons);
            ThemeManager.Apply(contentsWindow, ThemeManager.CurrentProfile);
            contentsWindow.Show(this);
            if (preview.IsText)
            {
                textViewButton.Checked = false;
                textViewButton.Checked = true;
            }
            else
            {
                base64ViewButton.Checked = false;
                base64ViewButton.Checked = true;
            }
        }

        private async Task SaveBlobToFileAsync(
            string tableName,
            string columnName,
            RowLocator locator,
            string filePath)
        {
            await Task.Run(() =>
            {
                string fullPath = Path.GetFullPath(filePath);
                string directory = Path.GetDirectoryName(fullPath)
                    ?? throw new InvalidOperationException(
                        "The selected file path does not have a parent directory.");
                string temporaryPath = Path.Combine(
                    directory, $".{Guid.NewGuid():N}.oraclover.tmp");
                try
                {
                    using OracleConnection connection =
                        new OracleConnection(connectionString);
                    connection.Open();
                    string quotedColumn = QuoteIdentifier(columnName);
                    string whereClause = string.Join(" AND ", locator.WhereClauses);
                    using OracleCommand lengthCommand = new OracleCommand(
                        $"SELECT DBMS_LOB.GETLENGTH({quotedColumn}) " +
                        $"FROM {QuoteIdentifier(tableName)} WHERE {whereClause}",
                        connection);
                    lengthCommand.BindByName = true;
                    lengthCommand.Parameters.AddRange(
                        CloneOracleParameters(locator.Parameters));

                    object? lengthValue = lengthCommand.ExecuteScalar();
                    if (lengthValue == null || lengthValue == DBNull.Value)
                    {
                        throw new InvalidOperationException("The selected BLOB value is NULL.");
                    }
                    long expectedLength = Convert.ToInt64(
                        lengthValue, CultureInfo.InvariantCulture);

                    using OracleCommand chunkCommand = new OracleCommand(
                        $"SELECT RAWTOHEX(DBMS_LOB.SUBSTR({quotedColumn}, " +
                        $"{BlobSqlChunkSize}, :lobOffset)) " +
                        $"FROM {QuoteIdentifier(tableName)} WHERE {whereClause}",
                        connection);
                    chunkCommand.BindByName = true;
                    chunkCommand.Parameters.AddRange(
                        CloneOracleParameters(locator.Parameters));
                    OracleParameter offsetParameter = chunkCommand.Parameters.Add(
                        "lobOffset", OracleDbType.Int64);

                    using FileStream output = new FileStream(
                        temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    long bytesWritten = 0;
                    while (bytesWritten < expectedLength)
                    {
                        long offset = bytesWritten + 1;
                        offsetParameter.Value = offset;
                        using OracleDataReader reader =
                            chunkCommand.ExecuteReader(
                                System.Data.CommandBehavior.SequentialAccess);
                        if (!reader.Read() || reader.IsDBNull(0))
                        {
                            throw new IOException(
                                $"The BLOB ended unexpectedly after {bytesWritten:N0} bytes.");
                        }
                        byte[] chunk = Convert.FromHexString(reader.GetString(0));

                        long remainingBytes = expectedLength - bytesWritten;
                        int expectedChunkSize = (int)Math.Min(
                            remainingBytes, BlobSqlChunkSize);
                        if (chunk.Length != expectedChunkSize)
                        {
                            throw new IOException(
                                $"Expected {expectedChunkSize:N0} BLOB bytes at offset " +
                                $"{offset:N0}, but received {chunk.Length:N0}.");
                        }

                        output.Write(chunk, 0, chunk.Length);
                        bytesWritten += chunk.Length;
                    }

                    output.Flush();
                    if (bytesWritten != expectedLength)
                    {
                        throw new IOException(
                            $"Only {bytesWritten:N0} of {expectedLength:N0} BLOB bytes " +
                            "were read; the incomplete file was discarded.");
                    }

                    output.Close();
                    File.Move(temporaryPath, fullPath, overwrite: true);
                }
                finally
                {
                    if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
                }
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

            monospaceGridItem.CheckedChanged += (_, _) =>
                SetGridMonospace(monospaceGridItem.Checked);
            viewMenu.DropDownItems.Add(monospaceGridItem);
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
            disconnectButton.Click += (_, _) => disconnectFromDatabase();
            newBrowserWindowItem.Click += (_, _) => openBrowserWindow();
            browseObjectsItem.Click += (_, _) =>
            {
                DatabaseObjectsForm browser =
                    new DatabaseObjectsForm(connectionString, Icon);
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
                AppErrorLog.Write(ex, $"Loading diagnostic: {title}");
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
                    _ = DetectDatabaseCharacterSetAsync();
                    await LoadTablesAsync(preserveSelection: true);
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
            bool isDarkTheme = ThemeManager.ParseColor(
                ThemeManager.CurrentProfile.Background).GetBrightness() < 0.5F;
            gridNullTextColor = isDarkTheme
                ? Color.FromArgb(130, 130, 130)
                : SystemColors.GrayText;
            stagedCellBackColor = isDarkTheme
                ? Color.FromArgb(92, 82, 42)
                : Color.FromArgb(255, 248, 205);
            standardGridFont = gridRows.DefaultCellStyle.Font ?? gridRows.Font;
            monospaceGridFont?.Dispose();
            monospaceGridFont = new Font(
                FontFamily.GenericMonospace,
                standardGridFont.Size,
                standardGridFont.Style);
            if (monospaceGridEnabled)
            {
                SetGridMonospace(true);
            }
            gridRows.Invalidate();
            if (gridLoadingPanel != null)
            {
                gridLoadingPanel.BackColor = ThemeManager.ParseColor(
                    ThemeManager.CurrentProfile.Surface);
                gridLoadingLabel.ForeColor = ThemeManager.ParseColor(
                    ThemeManager.CurrentProfile.Foreground);
            }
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

        private async Task LoadTablesAsync(bool preserveSelection = false)
        {
            int requestVersion = ++tableListRequestVersion;
            try
            {
                List<TableListEntry> tables = await Task.Run(() =>
                    MeasureLoad("Tables", "Load table names", () =>
                    {
                        List<TableListEntry> loadedTables = new List<TableListEntry>();
                        using OracleConnection connection = new OracleConnection(connectionString);
                        connection.Open();
                        using OracleCommand command = new OracleCommand(
                            "SELECT TABLE_NAME FROM USER_TABLES ORDER BY TABLE_NAME",
                            connection);
                        using OracleDataReader reader = command.ExecuteReader();
                        while (reader.Read())
                        {
                            loadedTables.Add(new TableListEntry(
                                reader.GetString(0), null, null, false));
                        }
                        return loadedTables;
                    },
                    result => $"{result.Count:N0} tables"));

                if (IsDisposed || Disposing || requestVersion != tableListRequestVersion)
                {
                    return;
                }

                allTables.Clear();
                allTables.AddRange(tables);
                Stopwatch listBindingTimer = Stopwatch.StartNew();
                lstTables.BeginUpdate();
                try
                {
                    lstTables.Items.Clear();
                    foreach (TableListEntry table in tables)
                    {
                        lstTables.Items.Add(table);
                    }
                }
                finally
                {
                    lstTables.EndUpdate();
                }
                listBindingTimer.Stop();
                RecordLoadTiming(
                    "Tables",
                    "Update table list",
                    listBindingTimer.Elapsed,
                    $"{tables.Count:N0} tables");

                if (preserveSelection) RestoreTableSelection();
                _ = LoadTableStatisticsAsync(requestVersion);
            }
            catch (Exception ex)
            {
                if (IsDisposed || Disposing ||
                    requestVersion != tableListRequestVersion) return;

                AppErrorLog.Write(ex, "Loading table names");
                isConnected = false;
                UpdateConnectionStatus(false);
                MessageBox.Show($"Error loading tables: {ex.Message}", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async Task LoadTableStatisticsAsync(int requestVersion)
        {
            try
            {
                Dictionary<string, TableStatistics> statistics = await Task.Run(() =>
                    MeasureLoad("Tables", "Load row-count and size statistics", () =>
                    {
                        Dictionary<string, TableStatistics> loadedStatistics =
                            new Dictionary<string, TableStatistics>(
                                StringComparer.OrdinalIgnoreCase);
                        using OracleConnection connection =
                            new OracleConnection(connectionString);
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
                            loadedStatistics[tableName] = new TableStatistics(
                                estimatedRowCount, reader.GetInt64(2));
                        }
                        return loadedStatistics;
                    },
                    result => $"{result.Count:N0} tables"));

                if (IsDisposed || Disposing || requestVersion != tableListRequestVersion)
                {
                    return;
                }

                Stopwatch updateTimer = Stopwatch.StartNew();
                UpdateTableListStatistics(requestVersion, statistics, failed: false);
                updateTimer.Stop();
                RecordLoadTiming(
                    "Tables",
                    "Update row-count and size labels",
                    updateTimer.Elapsed,
                    $"{statistics.Count:N0} tables");
            }
            catch (Exception ex)
            {
                if (IsDisposed || Disposing ||
                    requestVersion != tableListRequestVersion) return;

                AppErrorLog.Write(ex, "Loading table row-count and size statistics");
                UpdateTableListStatistics(
                    requestVersion,
                    new Dictionary<string, TableStatistics>(
                        StringComparer.OrdinalIgnoreCase),
                    failed: true);
                MessageBox.Show(
                    $"Error loading table row counts and sizes: {ex.Message}",
                    "Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void UpdateTableListStatistics(
            int requestVersion,
            IReadOnlyDictionary<string, TableStatistics> statistics,
            bool failed)
        {
            if (requestVersion != tableListRequestVersion) return;

            Dictionary<string, TableListEntry> updatedTables =
                new Dictionary<string, TableListEntry>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < allTables.Count; i++)
            {
                TableListEntry table = allTables[i];
                TableListEntry updated;
                if (statistics.TryGetValue(table.TableName, out TableStatistics? tableStatistics))
                {
                    updated = new TableListEntry(
                        table.TableName,
                        tableStatistics.EstimatedRowCount,
                        tableStatistics.AllocatedBytes,
                        true);
                }
                else
                {
                    updated = new TableListEntry(
                        table.TableName, null, failed ? null : 0, true);
                }

                allTables[i] = updated;
                updatedTables.Add(updated.TableName, updated);
            }

            lstTables.BeginUpdate();
            try
            {
                for (int i = 0; i < lstTables.Items.Count; i++)
                {
                    if (lstTables.Items[i] is not TableListEntry visibleTable) continue;
                    if (updatedTables.TryGetValue(
                        visibleTable.TableName, out TableListEntry? updated))
                    {
                        lstTables.Items[i] = updated;
                    }
                }
            }
            finally
            {
                lstTables.EndUpdate();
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
                    "Discard the staged changes and open another table?",
                    "Discard staged changes",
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
            string? requestedWhereText = null,
            bool loadAllRows = false)
        {
            if (tableLoadCancellation != null) return;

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
            using CancellationTokenSource loadCancellation = new CancellationTokenSource();
            tableLoadCancellation = loadCancellation;
            CancellationToken cancellationToken = loadCancellation.Token;
            btnCancelTableLoad.Enabled = true;
            gridLoadingLabel.Text = "Loading rows...";
            btnLoadAllRows.Enabled = false;
            waitingForGridPaint = false;
            gridPaintTimingStarted = 0;
            gridPaintElapsedTicks = 0;
            lstTables.Enabled = false;
            txtSearch.Enabled = false;
            tableToolbar.Enabled = false;
            actionPanel.Enabled = false;
            gridRows.Enabled = false;
            gridLoadingPanel.Visible = true;
            gridLoadingPanel.BringToFront();
            UseWaitCursor = true;
            lblTableInfo.Text = $"Loading {tableName}...";
            Stopwatch endToEndTimer = Stopwatch.StartNew();

            try
            {
                var loaded = await Task.Run(async () =>
                {
                    DataTable table = new DataTable();
                    try
                    {
                        List<string> primaryKeyColumns;
                        List<string> uniqueKeyColumns;
                        List<string> largeObjectColumns = new List<string>();
                        List<string> blobColumns = new List<string>();
                        string? rowIdColumnName = null;
                        bool hasMoreRows = false;

                        using (OracleConnection connection = new OracleConnection(connectionString))
                        {
                            Stopwatch connectTimer = Stopwatch.StartNew();
                            await connection.OpenAsync(cancellationToken);
                            RecordLoadTiming("Table data", $"Connect: {tableName}",
                                connectTimer.Elapsed);

                            cancellationToken.ThrowIfCancellationRequested();
                            (primaryKeyColumns, uniqueKeyColumns) = await MeasureLoadAsync(
                                "Table data",
                                $"Load keys: {tableName}",
                                () => LoadKeyColumnsAsync(connection, tableName, cancellationToken),
                                result => $"{result.PrimaryKeyColumns.Count} primary, " +
                                    $"{result.UniqueKeyColumns.Count} unique-key columns");
                            cancellationToken.ThrowIfCancellationRequested();
                            List<(string ColumnName, string DataType)> columns = await MeasureLoadAsync(
                                "Table data",
                                $"Load column definitions: {tableName}",
                                () => LoadTableColumnsAsync(connection, tableName, cancellationToken),
                                result => $"{result.Count:N0} columns");
                            cancellationToken.ThrowIfCancellationRequested();
                            List<string> selectColumns = new List<string>(columns.Count + 1);
                            foreach ((string columnName, string dataType) in columns)
                            {
                                if (IsLargeObjectDataType(dataType))
                                {
                                    largeObjectColumns.Add(columnName);
                                    if (dataType == "BLOB") blobColumns.Add(columnName);
                                    string lobIndicator = dataType == "BLOB"
                                        ? "BLOB - right-click to view"
                                        : "CLOB - right-click to view";
                                    selectColumns.Add(
                                        $"CASE WHEN t.{QuoteIdentifier(columnName)} IS NULL " +
                                        $"THEN CAST(NULL AS VARCHAR2(30)) ELSE '{lobIndicator}' END " +
                                        $"AS {QuoteIdentifier(columnName)}");
                                }
                                else
                                {
                                    selectColumns.Add($"t.{QuoteIdentifier(columnName)}");
                                }
                            }

                            if (primaryKeyColumns.Count == 0)
                            {
                                string rowIdSuffix = Guid.NewGuid().ToString("N").ToUpperInvariant();
                                rowIdColumnName = $"ORC_RID_{rowIdSuffix[..22]}";
                                selectColumns.Add(
                                    $"ROWIDTOCHAR(t.ROWID) AS {QuoteIdentifier(rowIdColumnName)}");
                            }
                            string selectFrom =
                                $"SELECT {string.Join(", ", selectColumns)} " +
                                $"FROM {QuoteIdentifier(tableName)} t";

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
                            string selectQuery = loadAllRows
                                ? $"{selectFrom}{whereClause}{orderByClause}"
                                : $"SELECT * FROM ({selectFrom}{whereClause}{orderByClause}) " +
                                    $"WHERE ROWNUM <= {MaximumLoadedRows + 1}";

                            using (OracleCommand command = new OracleCommand(selectQuery, connection))
                            {
                                command.FetchSize = OracleFetchSizeBytes;
                                Stopwatch fetchTimer = Stopwatch.StartNew();
                                using DbDataReader reader =
                                    await command.ExecuteReaderAsync(cancellationToken);
                                (int fetchedRows, hasMoreRows) = await ReadTableRowsAsync(
                                    reader, table, loadAllRows, cancellationToken);
                                RecordLoadTiming(
                                    "Table data",
                                    $"Fetch rows: {tableName}",
                                    fetchTimer.Elapsed,
                                    $"{fetchedRows:N0} rows fetched, {columns.Count:N0} columns");
                            }
                        }

                        cancellationToken.ThrowIfCancellationRequested();
                        return (
                            Table: table,
                            PrimaryKeyColumns: primaryKeyColumns,
                            UniqueKeyColumns: uniqueKeyColumns,
                            LargeObjectColumns: largeObjectColumns,
                            BlobColumns: blobColumns,
                            RowIdColumnName: rowIdColumnName,
                            HasMoreRows: hasMoreRows);
                    }
                    catch
                    {
                        table.Dispose();
                        throw;
                    }
                });

                if (IsDisposed || Disposing || cancellationToken.IsCancellationRequested)
                {
                    loaded.Table.Dispose();
                    cancellationToken.ThrowIfCancellationRequested();
                    return;
                }
                currentTableName = tableName;
                metadataRequestVersion++;
                hasMoreRows = loaded.HasMoreRows;
                exactTableRowCount = hasMoreRows ? null : loaded.Table.Rows.Count;
                totalRowCountPending = hasMoreRows;
                loadedMetadata.Clear();
                loadingMetadata.Clear();
                currentPrimaryKeyColumns = loaded.PrimaryKeyColumns;
                currentUniqueKeyColumns = loaded.UniqueKeyColumns;
                currentLargeObjectColumns = new HashSet<string>(
                    loaded.LargeObjectColumns, StringComparer.OrdinalIgnoreCase);
                currentBlobColumns = new HashSet<string>(
                    loaded.BlobColumns, StringComparer.OrdinalIgnoreCase);
                currentRowIdColumnName = loaded.RowIdColumnName;
                cellFormattingTableName = tableName;
                cellFormattingCount = 0;
                cellFormattingElapsedTicks = 0;
                gridPaintTimingStarted = 0;
                gridPaintElapsedTicks = 0;
                waitingForGridPaint = true;
                editingWithoutPrimaryKey = false;
                pendingBlobEdits.Clear();
                gridConstraints.DataSource = null;
                gridTriggers.DataSource = null;
                gridIndexes.DataSource = null;
                gridTableDetails.DataSource = null;
                gridColumns.DataSource = null;
                Stopwatch bindingTimer = Stopwatch.StartNew();
                BindLoadedTable(
                    loaded.Table,
                    previousTextFilter,
                    previousWhereText,
                    previousWhereFilter,
                    previousSort);
                bindingTimer.Stop();
                RecordLoadTiming(
                    "Grid",
                    $"Bind table: {tableName}",
                    bindingTimer.Elapsed,
                    $"{loaded.Table.Rows.Count:N0} rows, " +
                        $"{loaded.Table.Columns.Count:N0} columns");
                UpdateGridPaintTimingState();
                _ = LoadSelectedMetadataAsync();
                if (hasMoreRows)
                {
                    _ = LoadExactTableRowCountAsync(
                        tableName, previousWhereFilter, metadataRequestVersion);
                }
            }
            catch (Exception ex) when (IsExpectedTableLoadCancellation(ex, cancellationToken))
            {
                if (ex is OracleException { Number: 12537 })
                {
                    AppErrorLog.Write(ex, $"Oracle connection closed while cancelling table load: {tableName}");
                }
                if (!IsDisposed && !Disposing)
                {
                    RestoreTableSelection();
                    UpdateTableInfo();
                }
            }
            catch (Exception ex)
            {
                if (IsDisposed || Disposing) return;
                AppErrorLog.Write(ex, $"Loading table data: {tableName}");
                RestoreTableSelection();
                UpdateTableInfo();
                MessageBox.Show($"Error loading table {tableName}: {ex.Message}", "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (tableLoadCancellationCallbacks != null)
                {
                    try
                    {
                        await tableLoadCancellationCallbacks;
                    }
                    catch (Exception ex)
                    {
                        AppErrorLog.Write(ex, $"Cancelling table load: {tableName}");
                    }
                    tableLoadCancellationCallbacks = null;
                }
                tableLoadCancellation = null;
                endToEndTimer.Stop();
                RecordLoadTiming(
                    "Table data",
                    $"End-to-end load: {tableName}",
                    endToEndTimer.Elapsed);
                if (!IsDisposed && !Disposing)
                {
                    lstTables.Enabled = tablesWereEnabled;
                    txtSearch.Enabled = searchWasEnabled;
                    tableToolbar.Enabled = toolbarWasEnabled;
                    actionPanel.Enabled = actionsWereEnabled;
                    gridRows.Enabled = gridWasEnabled;
                    gridLoadingPanel.Visible = false;
                    btnLoadAllRows.Visible = hasMoreRows;
                    btnLoadAllRows.Enabled = hasMoreRows;
                    UpdateGridPaintTimingState();
                    gridRows.Invalidate();
                    UseWaitCursor = false;
                }
            }
        }

        private static bool IsExpectedTableLoadCancellation(
            Exception exception, CancellationToken cancellationToken)
        {
            return cancellationToken.IsCancellationRequested &&
                (exception is OperationCanceledException ||
                    exception is OracleException { Number: 1013 or 12537 });
        }

        private async Task<T> MeasureLoadAsync<T>(
            string area,
            string operation,
            Func<Task<T>> action,
            Func<T, string> getDetails)
        {
            Stopwatch stopwatch = Stopwatch.StartNew();
            string details = "";
            try
            {
                T result = await action();
                details = getDetails(result);
                return result;
            }
            finally
            {
                RecordLoadTiming(area, operation, stopwatch.Elapsed, details);
            }
        }

        private static async Task<(int FetchedRows, bool HasMoreRows)> ReadTableRowsAsync(
            DbDataReader reader,
            DataTable table,
            bool loadAllRows,
            CancellationToken cancellationToken)
        {
            for (int i = 0; i < reader.FieldCount; i++)
            {
                table.Columns.Add(reader.GetName(i), reader.GetFieldType(i));
            }

            int fetchedRows = 0;
            bool hasMoreRows = false;
            object[] values = new object[reader.FieldCount];
            table.BeginLoadData();
            while (await reader.ReadAsync(cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();
                fetchedRows++;
                if (!loadAllRows && fetchedRows > MaximumLoadedRows)
                {
                    hasMoreRows = true;
                    break;
                }

                reader.GetValues(values);
                DataRow row = table.Rows.Add(values);
                row.AcceptChanges();
            }
            cancellationToken.ThrowIfCancellationRequested();
            table.EndLoadData();
            return (fetchedRows, hasMoreRows);
        }

        private void BindLoadedTable(
            DataTable table,
            string textFilter,
            string whereText,
            string whereFilter,
            List<SortTerm> sort)
        {
            currentTableChanges?.Dispose();
            currentTable = table;
            // The row reader accepts each loaded row before the tracker is attached.
            currentTableChanges = new ChangedRowsTracker(table, QueueActionButtonsUpdate);
            appliedWhereFilter = whereFilter;
            appliedSort = new List<SortTerm>(sort);
            txtRowFilter.Text = textFilter;
            txtWhereFilter.Text = whereText;
            table.DefaultView.RowFilter = BuildRowFilter(table, textFilter);
            table.DefaultView.Sort = "";
            BindRowsGrid(table);
            foreach (DataGridViewColumn column in gridRows.Columns)
            {
                column.SortMode = currentLargeObjectColumns.Contains(column.DataPropertyName)
                    ? DataGridViewColumnSortMode.NotSortable
                    : DataGridViewColumnSortMode.Programmatic;
                column.HeaderCell.SortGlyphDirection = SortOrder.None;
            }
            UpdateSortGlyphs();
            ApplyColumnStyles(currentPrimaryKeyColumns, currentUniqueKeyColumns);
            if (currentRowIdColumnName != null)
            {
                DataGridViewColumn? rowIdColumn =
                    gridRows.Columns[currentRowIdColumnName];
                if (rowIdColumn != null) rowIdColumn.Visible = false;
            }
            Stopwatch columnLayoutTimer = Stopwatch.StartNew();
            gridRows.AutoResizeColumns(DataGridViewAutoSizeColumnsMode.ColumnHeader);
            columnLayoutTimer.Stop();
            RecordLoadTiming(
                "Grid",
                $"Size columns: {currentTableName}",
                columnLayoutTimer.Elapsed,
                $"{gridRows.Columns.Count:N0} columns");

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

        private static async Task<(List<string> PrimaryKeyColumns, List<string> UniqueKeyColumns)>
            LoadKeyColumnsAsync(
                OracleConnection connection, string tableName, CancellationToken cancellationToken)
        {
            List<string> primaryKeyColumns = new List<string>();
            List<string> uniqueKeyColumns = new List<string>();
            using OracleCommand command = new OracleCommand(
                "SELECT cc.COLUMN_NAME, c.CONSTRAINT_TYPE " +
                "FROM USER_CONSTRAINTS c " +
                "JOIN USER_CONS_COLUMNS cc ON cc.CONSTRAINT_NAME = c.CONSTRAINT_NAME " +
                "WHERE c.TABLE_NAME = :tableName AND c.CONSTRAINT_TYPE IN ('P', 'U') " +
                "ORDER BY CASE c.CONSTRAINT_TYPE WHEN 'P' THEN 0 ELSE 1 END, cc.POSITION",
                connection);
            command.BindByName = true;
            command.Parameters.Add("tableName", OracleDbType.Varchar2).Value = tableName;

            using OracleDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                List<string> columns = reader.GetString(1) == "P"
                    ? primaryKeyColumns
                    : uniqueKeyColumns;
                columns.Add(reader.GetString(0));
            }

            return (primaryKeyColumns, uniqueKeyColumns);
        }

        private static async Task<List<(string ColumnName, string DataType)>> LoadTableColumnsAsync(
            OracleConnection connection,
            string tableName,
            CancellationToken cancellationToken)
        {
            List<(string ColumnName, string DataType)> columns =
                new List<(string ColumnName, string DataType)>();
            using OracleCommand command = new OracleCommand(
                "SELECT COLUMN_NAME, DATA_TYPE FROM USER_TAB_COLUMNS " +
                "WHERE TABLE_NAME = :tableName ORDER BY COLUMN_ID",
                connection);
            command.BindByName = true;
            command.Parameters.Add("tableName", OracleDbType.Varchar2).Value = tableName;

            using OracleDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                columns.Add((reader.GetString(0), reader.GetString(1)));
            }

            return columns;
        }

        private static bool IsLargeObjectDataType(string dataType)
        {
            return dataType is "BLOB" or "CLOB" or "NCLOB";
        }

        private void TabTableView_SelectedIndexChanged(object? sender, EventArgs e)
        {
            UpdateGridPaintTimingState();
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
                    MeasureLoad("Row count", $"Connect: {tableName}", () =>
                    {
                        connection.Open();
                        return true;
                    });
                    string whereClause = whereFilter.Length == 0
                        ? ""
                        : $" WHERE {whereFilter}";
                    using OracleCommand command = new OracleCommand(
                        $"SELECT COUNT(*) FROM {QuoteIdentifier(tableName)}{whereClause}",
                        connection);
                    return MeasureLoad("Row count", $"Count rows: {tableName}", () =>
                    {
                        using OracleDataReader reader = command.ExecuteReader();
                        if (!reader.Read())
                        {
                            throw new InvalidOperationException(
                                "The row-count query returned no result.");
                        }
                        return reader.GetInt64(0);
                    }, count => $"{count:N0} matching rows");
                });

                if (!IsCurrentTableRequest(tableName, requestVersion)) return;
                exactTableRowCount = totalRows;
            }
            catch (Exception ex)
            {
                if (!IsCurrentTableRequest(tableName, requestVersion)) return;

                AppErrorLog.Write(ex, $"Counting rows in table: {tableName}");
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

        private void ApplyColumnStyles(
            IReadOnlyCollection<string> primaryKeyColumns,
            IReadOnlyCollection<string> uniqueKeyColumns)
        {
            HashSet<string> primaryKeys = new HashSet<string>(
                primaryKeyColumns, StringComparer.OrdinalIgnoreCase);
            HashSet<string> uniqueKeys = new HashSet<string>(
                uniqueKeyColumns, StringComparer.OrdinalIgnoreCase);

            foreach (DataGridViewColumn column in gridRows.Columns)
            {
                bool isPrimaryKey = primaryKeys.Contains(column.Name);
                bool isUniqueKey = uniqueKeys.Contains(column.Name);
                DataColumn? dataColumn = currentTable?.Columns[column.DataPropertyName];
                bool isLargeObject = currentLargeObjectColumns.Contains(
                    column.DataPropertyName) ||
                    dataColumn != null && IsLargeObjectType(dataColumn.DataType);
                column.ReadOnly = isPrimaryKey || isLargeObject ||
                    string.Equals(column.Name, currentRowIdColumnName, StringComparison.OrdinalIgnoreCase);

                FontStyle style = FontStyle.Regular;
                if (isPrimaryKey || isUniqueKey) style |= FontStyle.Bold;
                if (style != FontStyle.Regular)
                {
                    column.DefaultCellStyle.Font = new Font(gridRows.Font, style);
                }
            }
        }

        private void SetGridMonospace(bool enabled)
        {
            monospaceGridEnabled = enabled;
            Font font = enabled ? monospaceGridFont! : standardGridFont;
            gridRows.Font = font;
            gridRows.DefaultCellStyle.Font = font;
            ApplyColumnStyles(currentPrimaryKeyColumns, currentUniqueKeyColumns);
            gridRows.Invalidate();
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
            DataRow[] addedRows = currentTable.Select(
                null, null, DataViewRowState.Added);
            DataRow[] deletedRows = currentTable.Select(
                null, null, DataViewRowState.Deleted);
            if (changedRows.Length == 0 && addedRows.Length == 0 &&
                deletedRows.Length == 0 && pendingBlobEdits.Count == 0)
            {
                return;
            }

            try
            {
                using OracleConnection connection = new OracleConnection(connectionString);
                connection.Open();
                using OracleTransaction transaction = connection.BeginTransaction();

                try
                {
                    foreach (DataRow row in deletedRows)
                    {
                        DeleteRow(
                            connection,
                            transaction,
                            currentTableName,
                            BuildRowLocator(currentTableName, row));
                    }

                    foreach (DataRow row in changedRows)
                    {
                        UpdateRow(connection, transaction, currentTableName,
                            currentPrimaryKeyColumns, currentRowIdColumnName, row);
                    }

                    foreach (DataRow row in addedRows)
                    {
                        InsertRow(connection, transaction, currentTableName, row,
                            currentRowIdColumnName);
                    }

                    foreach (PendingBlobEdit edit in pendingBlobEdits)
                    {
                        UpdateBlob(
                            connection,
                            transaction,
                            currentTableName,
                            edit.ColumnName,
                            edit.Locator,
                            edit.Bytes);
                    }

                    transaction.Commit();
                    currentTable.AcceptChanges();
                    RestorePrimaryKeyCellReadOnlyState();
                    pendingBlobEdits.Clear();
                    UpdateTableInfo();
                    UpdateActionButtons();
                    MessageBox.Show("Changes committed.", "Commit complete",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    AppErrorLog.Write(ex, $"Committing changes to table: {currentTableName}");
                    string message = ex.Message;
                    try
                    {
                        transaction.Rollback();
                    }
                    catch (Exception rollbackException)
                    {
                        AppErrorLog.Write(
                            rollbackException,
                            $"Rolling back failed commit for table: {currentTableName}");
                        message += $"{Environment.NewLine}Rollback failed: {rollbackException.Message}";
                    }

                    MessageBox.Show($"The changes were not committed: {message}", "Commit failed",
                        MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex, $"Committing changes to table: {currentTableName}");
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

        private static void InsertRow(
            OracleConnection connection,
            OracleTransaction transaction,
            string tableName,
            DataRow row,
            string? rowIdColumnName)
        {
            List<string> columns = new List<string>();
            List<string> placeholders = new List<string>();
            List<OracleParameter> parameters = new List<OracleParameter>();

            foreach (DataColumn column in row.Table.Columns)
            {
                if (string.Equals(column.ColumnName, rowIdColumnName,
                    StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                object value = row[column, DataRowVersion.Current];
                if (value == DBNull.Value) continue;

                string parameterName = $"value{parameters.Count}";
                columns.Add(QuoteIdentifier(column.ColumnName));
                placeholders.Add($":{parameterName}");
                parameters.Add(new OracleParameter(parameterName, value));
            }

            if (columns.Count == 0)
            {
                throw new InvalidOperationException(
                    $"Enter a value in at least one column before inserting into {tableName}.");
            }

            using OracleCommand command = new OracleCommand(
                $"INSERT INTO {QuoteIdentifier(tableName)} " +
                $"({string.Join(", ", columns)}) VALUES " +
                $"({string.Join(", ", placeholders)})",
                connection);
            command.Transaction = transaction;
            command.BindByName = true;
            command.Parameters.AddRange(parameters.ToArray());

            if (command.ExecuteNonQuery() != 1)
            {
                throw new InvalidOperationException(
                    $"Expected to insert one row into {tableName}.");
            }
        }

        private static void DeleteRow(
            OracleConnection connection,
            OracleTransaction transaction,
            string tableName,
            RowLocator locator)
        {
            using OracleCommand command = new OracleCommand(
                $"DELETE FROM {QuoteIdentifier(tableName)} " +
                $"WHERE {string.Join(" AND ", locator.WhereClauses)}",
                connection);
            command.Transaction = transaction;
            command.BindByName = true;
            command.Parameters.AddRange(CloneOracleParameters(locator.Parameters));

            int affectedRows = command.ExecuteNonQuery();
            if (affectedRows != 1)
            {
                throw new InvalidOperationException(
                    $"Expected to delete one row from {tableName}, but the database reported {affectedRows}.");
            }
        }

        private static void UpdateBlob(
            OracleConnection connection,
            OracleTransaction transaction,
            string tableName,
            string columnName,
            RowLocator locator,
            byte[] bytes)
        {
            using OracleCommand command = new OracleCommand(
                $"UPDATE {QuoteIdentifier(tableName)} " +
                $"SET {QuoteIdentifier(columnName)} = :blobValue " +
                $"WHERE {string.Join(" AND ", locator.WhereClauses)}",
                connection);
            command.Transaction = transaction;
            command.BindByName = true;
            command.Parameters.Add(
                new OracleParameter("blobValue", OracleDbType.Blob)
                {
                    Size = bytes.Length,
                    Value = bytes
                });
            command.Parameters.AddRange(CloneOracleParameters(locator.Parameters));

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
            pendingBlobEdits.Clear();
            gridRows.Refresh();
            UpdateActionButtons();
        }

        private async void BtnLoadAllRows_Click(object? sender, EventArgs e)
        {
            if (currentTableName == null || !hasMoreRows) return;

            string tableName = currentTableName;
            if (!ConfirmDiscardStagedChanges("Loading all rows")) return;

            string rowCount = exactTableRowCount.HasValue
                ? $"The database reports {exactTableRowCount.Value:N0} matching rows. "
                : "The table has more rows than the current limit. ";
            DialogResult result = MessageBox.Show(
                this,
                $"{rowCount}Loading every matching row may take a long time, use substantial " +
                    "memory, and make the application slow or unresponsive. Continue?",
                "Load all rows",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (result != DialogResult.Yes) return;

            await LoadTableAsync(
                tableName,
                preserveFilters: true,
                loadAllRows: true);
        }

        private void RestorePrimaryKeyCellReadOnlyState()
        {
            foreach (DataGridViewRow gridRow in gridRows.Rows)
            {
                if (gridRow.IsNewRow) continue;

                foreach (string primaryKeyColumn in currentPrimaryKeyColumns)
                {
                    DataGridViewColumn? column = gridRows.Columns[primaryKeyColumn];
                    if (column != null)
                    {
                        gridRow.Cells[column.Index].ReadOnly = true;
                    }
                }
            }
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

            if (HasStagedChanges())
            {
                DialogResult result = MessageBox.Show(
                    "Refreshing will discard staged changes. Continue?",
                    "Discard staged changes",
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
                AppErrorLog.Write(ex, $"Exporting table to CSV: {currentTableName}");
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
                string.Equals(columnName, currentRowIdColumnName, StringComparison.Ordinal) ||
                currentLargeObjectColumns.Contains(columnName))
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
                AppErrorLog.Write(ex, "Applying table filter or ordering expression");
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
                    currentLargeObjectColumns.Contains(column.ColumnName) ||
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

        private void BtnAddRow_Click(object? sender, EventArgs e)
        {
            if (currentTable == null ||
                (currentPrimaryKeyColumns.Count == 0 && !editingWithoutPrimaryKey))
            {
                return;
            }

            if (!gridRows.EndEdit())
            {
                MessageBox.Show(
                    "Correct the invalid cell value before adding a row.",
                    "Cannot add row",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            if (txtRowFilter.Text.Length > 0)
            {
                txtRowFilter.Clear();
            }

            DataRow newRow = currentTable.NewRow();
            currentTable.Rows.Add(newRow);
            DataGridViewRow? gridRow = null;
            foreach (DataGridViewRow candidate in gridRows.Rows)
            {
                if (candidate.DataBoundItem is DataRowView rowView &&
                    ReferenceEquals(rowView.Row, newRow))
                {
                    gridRow = candidate;
                    break;
                }
            }

            if (gridRow != null)
            {
                DataGridViewCell? firstEditableCell = null;
                foreach (DataGridViewCell cell in gridRow.Cells)
                {
                    DataGridViewColumn column = gridRows.Columns[cell.ColumnIndex];
                    if (currentPrimaryKeyColumns.Exists(key =>
                        string.Equals(
                            key,
                            column.DataPropertyName,
                            StringComparison.OrdinalIgnoreCase)))
                    {
                        cell.ReadOnly = false;
                    }

                    if (firstEditableCell == null && !cell.ReadOnly && cell.Visible)
                    {
                        firstEditableCell = cell;
                    }
                }

                if (firstEditableCell != null)
                {
                    gridRows.CurrentCell = firstEditableCell;
                    gridRows.BeginEdit(true);
                }
            }

            UpdateActionButtons();
        }

        private void BtnDeleteRow_Click(object? sender, EventArgs e)
        {
            if (currentTable == null ||
                (currentPrimaryKeyColumns.Count == 0 && !editingWithoutPrimaryKey) ||
                gridRows.CurrentRow?.DataBoundItem is not DataRowView rowView)
            {
                return;
            }

            if (!gridRows.EndEdit())
            {
                MessageBox.Show(
                    "Correct the invalid cell value before deleting a row.",
                    "Cannot delete row",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            string prompt = rowView.Row.RowState == DataRowState.Added
                ? "Discard this staged new row?"
                : "Stage deletion of the selected database row?";
            if (MessageBox.Show(
                this,
                prompt,
                "Delete row",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }

            if (rowView.Row.RowState == DataRowState.Added)
            {
                currentTable.Rows.Remove(rowView.Row);
            }
            else
            {
                pendingBlobEdits.RemoveAll(edit => ReferenceEquals(edit.Row, rowView.Row));
                rowView.Row.Delete();
            }

            UpdateActionButtons();
        }

        private void GridRows_CellValueChanged(object? sender, DataGridViewCellEventArgs e)
        {
            UpdateActionButtons();
        }

        private void GridRows_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            long started = Stopwatch.GetTimestamp();
            try
            {
                if (e.CellStyle != null &&
                    IsStagedCell(e.RowIndex, e.ColumnIndex))
                {
                    e.CellStyle.BackColor = stagedCellBackColor;
                }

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
                    e.CellStyle.ForeColor = gridNullTextColor;
                }
            }
            finally
            {
                cellFormattingCount++;
                cellFormattingElapsedTicks += Stopwatch.GetTimestamp() - started;
            }
        }

        private bool IsStagedCell(int rowIndex, int columnIndex)
        {
            if (rowIndex < 0 || rowIndex >= gridRows.Rows.Count ||
                columnIndex < 0 || columnIndex >= gridRows.Columns.Count ||
                gridRows.Rows[rowIndex].DataBoundItem is not DataRowView rowView ||
                rowView.Row.RowState != DataRowState.Modified)
            {
                return false;
            }

            string columnName = gridRows.Columns[columnIndex].DataPropertyName;
            DataColumn? column = rowView.Row.Table.Columns[columnName];
            return column != null &&
                !Equals(
                    rowView.Row[column, DataRowVersion.Original],
                    rowView.Row[column, DataRowVersion.Current]);
        }

        private void GridRows_Paint(object? sender, PaintEventArgs e)
        {
            if (!waitingForGridPaint) return;

            UpdateGridPaintTimingState();
            if (gridPaintTimingStarted == 0) return;

            gridPaintElapsedTicks += Stopwatch.GetTimestamp() - gridPaintTimingStarted;
            gridPaintTimingStarted = 0;
            waitingForGridPaint = false;
            TimeSpan elapsed = TimeSpan.FromSeconds(
                gridPaintElapsedTicks / (double)Stopwatch.Frequency);
            RecordLoadTiming(
                "Grid",
                $"Visible time to first paint: {currentTableName}",
                elapsed,
                $"{gridRows.Rows.Count:N0} grid rows");
        }

        private void UpdateGridPaintTimingState()
        {
            if (!waitingForGridPaint) return;

            bool shouldMeasure = !IsDisposed && !Disposing &&
                Visible && WindowState != FormWindowState.Minimized &&
                tabTableView.SelectedTab == tabData &&
                gridRows.Visible && gridRows.Enabled &&
                !gridLoadingPanel.Visible;
            long now = Stopwatch.GetTimestamp();
            if (shouldMeasure && gridPaintTimingStarted == 0)
            {
                gridPaintTimingStarted = now;
            }
            else if (!shouldMeasure && gridPaintTimingStarted != 0)
            {
                gridPaintElapsedTicks += now - gridPaintTimingStarted;
                gridPaintTimingStarted = 0;
            }
        }

        private bool HasStagedChanges()
        {
            gridRows.EndEdit();
            return HasTableChanges() ||
                pendingBlobEdits.Count > 0;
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

            if (!HasTableChanges() &&
                pendingBlobEdits.Count == 0)
            {
                return true;
            }

            return MessageBox.Show(
                this,
                $"{operation} will discard staged changes. Continue?",
                "Discard staged changes",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        private void UpdateActionButtons()
        {
            UpdateTableInfo();
            bool canEdit = currentTable != null &&
                (currentPrimaryKeyColumns.Count > 0 || editingWithoutPrimaryKey) &&
                !gridRows.ReadOnly;
            bool canCommit = canEdit &&
                (HasTableChanges() || pendingBlobEdits.Count > 0);
            btnAddRow.Enabled = canEdit;
            btnDeleteRow.Enabled = canEdit &&
                gridRows.CurrentRow?.DataBoundItem is DataRowView;
            btnCommit.Enabled = canCommit;
            btnRollback.Enabled = canCommit;
        }

        private void QueueActionButtonsUpdate()
        {
            if (actionButtonsUpdateQueued || IsDisposed || Disposing || !IsHandleCreated) return;

            actionButtonsUpdateQueued = true;
            // DataView can notify the grid before the row-change event updates the tracker.
            BeginInvoke((Action)(() =>
            {
                actionButtonsUpdateQueued = false;
                if (!IsDisposed && !Disposing) UpdateActionButtons();
            }));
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
                btnLoadAllRows.Visible = false;
                btnLoadAllRows.Enabled = false;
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
            bool changesPending =
                HasTableChanges() ||
                pendingBlobEdits.Count > 0;
            lblTableInfo.Text =
                $"{currentTableName} — {columnCount} columns, {rowCount}{editStatus}" +
                (changesPending ? " | staged changes not committed" : "");
            lblTableSummary.Text = $"Connected as {connectionIdentity}" +
                (changesPending ? " | staged changes not committed" : "");
            btnRefreshTable.Enabled = true;
            btnExportCsv.Enabled = true;
            btnApplyWhere.Enabled = true;
            btnLoadAllRows.Visible = hasMoreRows;
            btnLoadAllRows.Enabled = hasMoreRows && tableLoadCancellation == null;
        }

        private void RestoreTableSelection()
        {
            if (currentTableName == null)
            {
                lstTables.ClearSelected();
                return;
            }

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

        private bool HasTableChanges() => currentTableChanges?.HasChanges == true;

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

            string details;
            if (!tableEntry.StatisticsLoaded)
            {
                details = "Rows: ...  |  Allocated data: ...";
            }
            else if (!tableEntry.AllocatedBytes.HasValue)
            {
                details = "Statistics unavailable";
            }
            else
            {
                string rowCount = tableEntry.EstimatedRowCount.HasValue
                    ? $"Rows: ~{tableEntry.EstimatedRowCount.Value:N0}"
                    : "Rows: no statistics";
                details =
                    $"{rowCount}  |  Allocated data: " +
                    FormatStorageSize(tableEntry.AllocatedBytes.Value);
            }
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
            if (HasStagedChanges() && MessageBox.Show(
                    "There are changes that have not been committed. Discard them and close?",
                    "Uncommitted changes",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                e.Cancel = true;
                return;
            }

            CancelTableLoad();
        }

        private static string QuoteIdentifier(string identifier)
        {
            return $"\"{identifier.Replace("\"", "\"\"")}\"";
        }
    }
}

using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Oracle.ManagedDataAccess.Client;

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
        private sealed record PendingBlobEdit(
            DataRow Row,
            string ColumnName,
            RowLocator Locator,
            byte[] Bytes,
            byte[]? OriginalBytes);
        internal sealed record TableListEntry(
            string TableName,
            long? EstimatedRowCount,
            long? AllocatedBytes,
            bool StatisticsLoaded);
        internal sealed record TableStatistics(long? EstimatedRowCount, long AllocatedBytes);
        private enum TableListSort
        {
            NameAscending, NameDescending, RowsDescending, RowsAscending,
            SizeDescending, SizeAscending
        }
        private sealed record TableSortOption(string Label, TableListSort Sort)
        {
            public override string ToString() => Label;
        }
        private sealed class BufferedTableGrid : DataGridView
        {
            public BufferedTableGrid() => DoubleBuffered = true;
        }
        private sealed record LoadTiming(
            DateTimeOffset Timestamp,
            string Area,
            string Operation,
            long ElapsedMilliseconds,
            string Details);

        private readonly string? oracleConnectionString;
        private readonly bool isDemoMode;
        private string connectionString => oracleConnectionString ??
            throw new InvalidOperationException("Oracle access is disabled in offline demo mode.");
        private readonly bool usesTcps;
        private readonly string connectionIdentity;
        private readonly Action openBrowserWindow;
        private readonly Action disconnectFromDatabase;
        private Font standardGridFont = null!;
        private Font? monospaceGridFont;
        private readonly List<TableListEntry> allTables = new List<TableListEntry>();
        private readonly BindingSource tableRowsBinding = new BindingSource();
        private readonly List<PendingBlobEdit> pendingBlobEdits =
            new List<PendingBlobEdit>();
        private readonly List<SqlWorksheetForm> openWorksheets = new List<SqlWorksheetForm>();
        private readonly List<DatabaseObjectsForm> openObjectBrowsers =
            new List<DatabaseObjectsForm>();
        private readonly HashSet<string> loadedMetadata = new HashSet<string>();
        private readonly HashSet<string> loadingMetadata = new HashSet<string>();
        private readonly SemaphoreSlim metadataPrefetchLock = new SemaphoreSlim(1, 1);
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
        private Dictionary<string, string> currentColumnTypes =
            new Dictionary<string, string>(StringComparer.Ordinal);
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
        private bool rebuildingTableList;
        private bool reconnectCheckInProgress;
        private bool userSelectedTextEncoding;
        private bool applyingDetectedTextEncoding;
        private bool hasMoreRows;
        private TablePageCursor? tablePageCursor;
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
        private bool committingTableChanges;
        private string? cellFormattingTableName;
        private long cellFormattingCount;
        private long cellFormattingElapsedTicks;

        public DatabaseBrowserForm(
            string connectionString,
            bool usesTcps,
            string connectionIdentity,
            Action openBrowserWindow,
            Action disconnectFromDatabase)
            : this(connectionString, usesTcps, connectionIdentity,
                openBrowserWindow, disconnectFromDatabase, false)
        {
        }

        internal static DatabaseBrowserForm CreateDemo(
            Action openBrowserWindow, Action disconnectFromDatabase) =>
            new DatabaseBrowserForm(null, false, "OFFLINE DEMO - fictional data",
                openBrowserWindow, disconnectFromDatabase, true);

        private DatabaseBrowserForm(
            string? connectionString,
            bool usesTcps,
            string connectionIdentity,
            Action openBrowserWindow,
            Action disconnectFromDatabase,
            bool isDemoMode)
        {
            if (!isDemoMode) ArgumentNullException.ThrowIfNull(connectionString);
            this.isDemoMode = isDemoMode;
            oracleConnectionString = connectionString;
            InitializeComponent();
            InitializeGridLoadingOverlay();
            InitializeTextEncodingSelector();
            this.usesTcps = usesTcps;
            this.connectionIdentity = connectionIdentity;
            this.openBrowserWindow = openBrowserWindow;
            this.disconnectFromDatabase = disconnectFromDatabase;
            lstTables.DrawMode = DrawMode.OwnerDrawFixed;
            lstTables.DrawItem += LstTables_DrawItem;
            cmbTableSort.Items.AddRange(new object[]
            {
                new TableSortOption("Name (A to Z)", TableListSort.NameAscending),
                new TableSortOption("Name (Z to A)", TableListSort.NameDescending),
                new TableSortOption("Rows (most first)", TableListSort.RowsDescending),
                new TableSortOption("Rows (fewest first)", TableListSort.RowsAscending),
                new TableSortOption("Size (largest first)", TableListSort.SizeDescending),
                new TableSortOption("Size (smallest first)", TableListSort.SizeAscending)
            });
            cmbTableSort.SelectedIndex = 0;
            cmbTableSort.SelectedIndexChanged += (_, _) => RebuildTableList();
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

            Text = "Table Browser";

            string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "icon.ico");
            Icon? applicationIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (applicationIcon == null && File.Exists(iconPath))
            {
                applicationIcon = new Icon(iconPath);
            }

            if (applicationIcon != null) Icon = applicationIcon;

            isConnected = false;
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
            btnLoadMoreRows.Click += BtnLoadMoreRows_Click;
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
                if (tableLoadCancellation == null) CloseTablePageCursor();
                currentTableChanges?.Dispose();
                tableRowsBinding.Dispose();
                ThemeManager.ProfileChanged -= ApplyThemeProfile;
                monospaceGridFont?.Dispose();
            };
            reconnectTimer.Interval = 5000;
            reconnectTimer.Tick += ReconnectTimer_Tick;
            UpdateTabHeaderFill();
            ApplyThemeProfile();
            LayoutMainHeader();
            if (isDemoMode)
            {
                InitializeDemo();
            }
            else
            {
                reconnectTimer.Start();
                ReconnectTimer_Tick(this, EventArgs.Empty);
            }
        }

        private void SetCurrentTableName(string tableName)
        {
            currentTableName = tableName;
            Text = $"Table Browser - {tableName}";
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
            if (isDemoMode)
            {
                lblStatus.BackColor = Color.DarkOrange;
                lblStatus.ForeColor = ThemeManager.GetReadableTextColor(lblStatus.BackColor);
                lblStatus.Text = "OFFLINE DEMO";
                return;
            }
            lblStatus.BackColor = isConnected ? System.Drawing.Color.Green : System.Drawing.Color.Red;
            lblStatus.ForeColor = ThemeManager.GetReadableTextColor(lblStatus.BackColor);
            string transport = usesTcps ? "TCPS" : "TCP";
            lblStatus.Text = isConnected
                ? $"Connected | {transport}"
                : $"Reconnecting | {transport}";
        }

        private async void ReconnectTimer_Tick(object? sender, EventArgs e)
        {
            if (reconnectCheckInProgress || committingTableChanges || IsDisposed || Disposing) return;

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
                ? Color.FromArgb(165, 165, 165)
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

        private void DatabaseBrowserForm_FormClosing(object? sender, FormClosingEventArgs e)
        {
            if (committingTableChanges)
            {
                e.Cancel = true;
                MessageBox.Show(this, "Wait for the table commit to finish.",
                    "Commit in progress", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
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

            foreach (SqlWorksheetForm worksheet in openWorksheets.ToArray())
            {
                worksheet.Close();
                if (!worksheet.IsDisposed)
                {
                    e.Cancel = true;
                    return;
                }
            }
            CancelTableLoad();
        }

        private static string QuoteIdentifier(string identifier)
        {
            return OracleIdentifier.Quote(identifier);
        }
    }
}

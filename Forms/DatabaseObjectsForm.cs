using System;
using System.Data;
using System.Drawing;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover
{
    internal sealed class DatabaseObjectsForm : Form
    {
        private static readonly string[] ObjectTypes =
        {
            "All types",
            "PROCEDURE",
            "FUNCTION",
            "PACKAGE",
            "PACKAGE BODY",
            "VIEW",
            "TRIGGER",
            "SEQUENCE",
            "TYPE",
            "TYPE BODY",
            "SYNONYM",
            "MATERIALIZED VIEW",
            "INDEX"
        };

        private static readonly string[] SourceTypes =
        {
            "FUNCTION",
            "PROCEDURE",
            "PACKAGE",
            "PACKAGE BODY",
            "TRIGGER",
            "TYPE",
            "TYPE BODY"
        };

        private readonly string? oracleConnectionString;
        private string connectionString => oracleConnectionString ??
            throw new InvalidOperationException("Oracle access is disabled in offline demo mode.");
        private bool isDemoMode => oracleConnectionString == null;
        private readonly ComboBox typeFilter = new ComboBox();
        private readonly DataGridView objectsGrid = new DataGridView();
        private readonly RichTextBox sourceView = new RichTextBox();
        private readonly Label statusLabel = new Label();
        private DataTable objects = new DataTable();
        private int sourceRequestVersion;

        public DatabaseObjectsForm(string connectionString, Icon? icon)
            : this(connectionString, icon, false, null)
        {
        }

        internal DatabaseObjectsForm(string connectionString, Icon? icon, string connectionIdentity)
            : this(connectionString, icon, false, connectionIdentity)
        {
        }

        internal static DatabaseObjectsForm CreateDemo(Icon? icon) =>
            new DatabaseObjectsForm(null, icon, true, "OFFLINE DEMO - fictional data");

        private DatabaseObjectsForm(string? connectionString, Icon? icon, bool demo, string? connectionIdentity)
        {
            if (!demo) ArgumentNullException.ThrowIfNull(connectionString);
            oracleConnectionString = connectionString;
            Text = demo ? "Database Objects - OFFLINE DEMO (Read-only)" : "Database Objects (Read-only)";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(1050, 760);
            MinimumSize = new Size(800, 600);
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            Icon = icon;

            Label warningLabel = new Label
            {
                AutoEllipsis = true,
                Dock = DockStyle.Fill,
                ForeColor = Color.DarkRed,
                Padding = new Padding(8, 0, 8, 0),
                Text = "Read-only. Altering procedures, functions, packages, triggers, or views can break applications. " +
                    "Only experienced Oracle users should modify these objects.",
                TextAlign = ContentAlignment.MiddleLeft
            };
            if (demo) warningLabel.Text = "OFFLINE DEMO: fictional objects and definitions; no database connection.";

            Label filterLabel = new Label
            {
                AutoSize = true,
                Margin = new Padding(4, 8, 4, 0),
                Text = "Object type:"
            };
            typeFilter.DropDownStyle = ComboBoxStyle.DropDownList;
            typeFilter.Items.AddRange(ObjectTypes);
            typeFilter.SelectedIndex = 0;
            typeFilter.Width = 190;
            typeFilter.Margin = new Padding(4);

            FlowLayoutPanel filterPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false
            };
            filterPanel.Controls.Add(filterLabel);
            filterPanel.Controls.Add(typeFilter);

            objectsGrid.AllowUserToAddRows = false;
            objectsGrid.AllowUserToDeleteRows = false;
            objectsGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells;
            objectsGrid.Dock = DockStyle.Fill;
            objectsGrid.ReadOnly = true;
            objectsGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            objectsGrid.MultiSelect = false;

            Label sourceLabel = new Label
            {
                Dock = DockStyle.Top,
                Padding = new Padding(6, 0, 0, 0),
                Text = "Definition (read-only)",
                TextAlign = ContentAlignment.MiddleLeft,
                Height = 26
            };
            sourceView.Dock = DockStyle.Fill;
            sourceView.Font = new Font("Consolas", 9F);
            sourceView.ReadOnly = true;
            sourceView.WordWrap = false;
            sourceView.ScrollBars = RichTextBoxScrollBars.Both;

            Panel sourcePanel = new Panel { Dock = DockStyle.Fill };
            sourcePanel.Controls.Add(sourceView);
            sourcePanel.Controls.Add(sourceLabel);

            SplitContainer objectSplit = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                Panel1MinSize = 120,
                Panel2MinSize = 120,
                Size = new Size(1000, 620),
                SplitterDistance = 300
            };
            objectSplit.Panel1.Controls.Add(objectsGrid);
            objectSplit.Panel2.Controls.Add(sourcePanel);

            statusLabel.AutoEllipsis = true;
            statusLabel.Dock = DockStyle.Fill;
            statusLabel.Padding = new Padding(6, 0, 0, 0);
            statusLabel.Text = "Loading user objects...";
            statusLabel.TextAlign = ContentAlignment.MiddleLeft;

            TableLayoutPanel layout = new TableLayoutPanel
            {
                ColumnCount = 1,
                Dock = DockStyle.Fill,
                Padding = new Padding(8),
                RowCount = 4
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
            layout.Controls.Add(warningLabel, 0, 0);
            layout.Controls.Add(filterPanel, 0, 1);
            layout.Controls.Add(objectSplit, 0, 2);
            layout.Controls.Add(statusLabel, 0, 3);
            Controls.Add(layout);
            if (connectionIdentity != null)
            {
                Controls.Add(new Label
                {
                    AutoEllipsis = true,
                    Dock = DockStyle.Top,
                    Height = 24,
                    Padding = new Padding(8, 0, 0, 0),
                    Text = $"Connection: {connectionIdentity}",
                    TextAlign = ContentAlignment.MiddleLeft
                });
            }

            typeFilter.SelectedIndexChanged += (_, _) => ApplyTypeFilter();
            objectsGrid.SelectionChanged += async (_, _) => await LoadSelectedDefinitionAsync();
            Shown += async (_, _) => await LoadObjectsAsync();
            ThemeManager.Apply(this, ThemeManager.CurrentProfile);
        }

        private async Task LoadObjectsAsync()
        {
            if (isDemoMode)
            {
                objects = DemoData.CreateObjects();
                objectsGrid.DataSource = objects;
                ApplyTypeFilter();
                return;
            }
            typeFilter.Enabled = false;
            objectsGrid.Enabled = false;

            try
            {
                DataTable loadedObjects = await Task.Run(() =>
                {
                    DataTable result = new DataTable();
                    using OracleConnection connection = new OracleConnection(connectionString);
                    connection.Open();
                    using OracleCommand command = new OracleCommand(
                        "SELECT OBJECT_NAME, OBJECT_TYPE, STATUS, CREATED, LAST_DDL_TIME " +
                        "FROM USER_OBJECTS ORDER BY OBJECT_TYPE, OBJECT_NAME",
                        connection);
                    using OracleDataReader reader = command.ExecuteReader();
                    result.Load(reader);
                    return result;
                });

                if (IsDisposed || Disposing) return;
                objects = loadedObjects;
                objectsGrid.DataSource = objects;
                typeFilter.Enabled = true;
                objectsGrid.Enabled = true;
                ApplyTypeFilter();
            }
            catch (Exception ex)
            {
                if (IsDisposed || Disposing) return;
                AppErrorLog.Write(ex, "Loading database objects");
                statusLabel.Text = "Unable to load user objects.";
                MessageBox.Show($"Unable to load user objects: {ex.Message}",
                    "Database Objects", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ApplyTypeFilter()
        {
            if (objects.Columns.Count == 0) return;

            string selectedType = typeFilter.SelectedItem?.ToString() ?? ObjectTypes[0];
            objects.DefaultView.RowFilter = selectedType == ObjectTypes[0]
                ? ""
                : $"OBJECT_TYPE = '{selectedType.Replace("'", "''")}'";
            statusLabel.Text =
                $"{objects.DefaultView.Count} object(s) shown. This window is read-only.";
        }

        private async Task LoadSelectedDefinitionAsync()
        {
            if (objectsGrid.CurrentRow?.DataBoundItem is not DataRowView selectedObject)
            {
                sourceView.Clear();
                return;
            }

            string objectName = Convert.ToString(selectedObject["OBJECT_NAME"]) ?? "";
            string objectType = Convert.ToString(selectedObject["OBJECT_TYPE"]) ?? "";
            int requestVersion = ++sourceRequestVersion;
            sourceView.Clear();
            if (isDemoMode)
            {
                sourceView.Text = DemoData.GetObjectDefinition(objectName);
                statusLabel.Text = $"OFFLINE DEMO - fictional {objectType} {objectName}.";
                return;
            }
            statusLabel.Text = $"Loading {objectType} definition...";

            if (objectType != "VIEW" && Array.IndexOf(SourceTypes, objectType) < 0)
            {
                sourceView.Text = $"Definition text is not available for {objectType}.";
                statusLabel.Text = "Object metadata is read-only.";
                return;
            }

            try
            {
                string definition = await Task.Run(
                    () => LoadDefinition(objectName, objectType));
                if (IsDisposed || Disposing || requestVersion != sourceRequestVersion) return;

                sourceView.Text = definition.Length == 0
                    ? "No definition text is available."
                    : definition;
                statusLabel.Text = $"{objectType} {objectName} — read-only definition.";
            }
            catch (Exception ex)
            {
                if (IsDisposed || Disposing || requestVersion != sourceRequestVersion) return;
                AppErrorLog.Write(
                    ex,
                    $"Loading definition for database object: {objectType} {objectName}");
                sourceView.Text = "";
                statusLabel.Text = $"Unable to load definition for {objectName}.";
                MessageBox.Show(
                    $"Unable to load the definition for {objectName}: {ex.Message}",
                    "Database Objects", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private string LoadDefinition(string objectName, string objectType)
        {
            using OracleConnection connection = new OracleConnection(connectionString);
            connection.Open();

            string query = objectType == "VIEW"
                ? "SELECT TEXT FROM USER_VIEWS WHERE VIEW_NAME = :objectName"
                : "SELECT TEXT FROM USER_SOURCE " +
                    "WHERE NAME = :objectName AND TYPE = :objectType ORDER BY LINE";
            using OracleCommand command = new OracleCommand(query, connection);
            command.BindByName = true;
            command.Parameters.Add("objectName", OracleDbType.Varchar2).Value = objectName;
            if (objectType != "VIEW")
            {
                command.Parameters.Add("objectType", OracleDbType.Varchar2).Value = objectType;
            }

            using OracleDataReader reader = command.ExecuteReader();
            StringBuilder definition = new StringBuilder();
            while (reader.Read())
            {
                if (!reader.IsDBNull(0))
                {
                    definition.Append(reader.GetString(0));
                }
            }

            return definition.ToString();
        }
    }
}

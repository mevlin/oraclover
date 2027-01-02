#nullable enable

namespace Oraclover
{
    partial class DatabaseBrowserForm
    {
        private System.ComponentModel.IContainer? components = null;
        private System.Windows.Forms.ListBox lstTables = null!;
        private System.Windows.Forms.Panel tableSortPanel = null!;
        private System.Windows.Forms.Label lblTableSort = null!;
        private System.Windows.Forms.ComboBox cmbTableSort = null!;
        private System.Windows.Forms.Label lblStatus = null!;
        private System.Windows.Forms.Label lblTableSummary = null!;
        private System.Windows.Forms.TextBox txtSearch = null!;
        private System.Windows.Forms.SplitContainer splitBrowser = null!;
        private System.Windows.Forms.FlowLayoutPanel tableToolbar = null!;
        private System.Windows.Forms.TextBox txtRowFilter = null!;
        private System.Windows.Forms.Label lblWhere = null!;
        private System.Windows.Forms.TextBox txtWhereFilter = null!;
        private System.Windows.Forms.Button btnApplyWhere = null!;
        private System.Windows.Forms.Button btnRefreshTable = null!;
        private System.Windows.Forms.Button btnExportCsv = null!;
        private System.Windows.Forms.Panel tabHeaderFill = null!;
        private System.Windows.Forms.DataGridView gridRows = null!;
        private System.Windows.Forms.Panel tableInfoPanel = null!;
        private System.Windows.Forms.Label lblTableInfo = null!;
        private System.Windows.Forms.Button btnLoadAllRows = null!;
        private System.Windows.Forms.Button btnLoadMoreRows = null!;
        private System.Windows.Forms.FlowLayoutPanel actionPanel = null!;
        private System.Windows.Forms.Button btnAddRow = null!;
        private System.Windows.Forms.Button btnDeleteRow = null!;
        private System.Windows.Forms.Button btnCommit = null!;
        private System.Windows.Forms.Button btnRollback = null!;
        private System.Windows.Forms.Button btnEnableEditing = null!;
        private System.Windows.Forms.TabControl tabTableView = null!;
        private System.Windows.Forms.TabPage tabData = null!;
        private System.Windows.Forms.TabPage tabColumns = null!;
        private System.Windows.Forms.TabPage tabConstraints = null!;
        private System.Windows.Forms.TabPage tabTriggers = null!;
        private System.Windows.Forms.TabPage tabIndexes = null!;
        private System.Windows.Forms.TabPage tabDetails = null!;
        private System.Windows.Forms.DataGridView gridConstraints = null!;
        private System.Windows.Forms.DataGridView gridTriggers = null!;
        private System.Windows.Forms.DataGridView gridIndexes = null!;
        private System.Windows.Forms.DataGridView gridTableDetails = null!;
        private System.Windows.Forms.DataGridView gridColumns = null!;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }

            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            lstTables = new System.Windows.Forms.ListBox();
            tableSortPanel = new System.Windows.Forms.Panel();
            lblTableSort = new System.Windows.Forms.Label();
            cmbTableSort = new System.Windows.Forms.ComboBox();
            lblStatus = new System.Windows.Forms.Label();
            lblTableSummary = new System.Windows.Forms.Label();
            txtSearch = new System.Windows.Forms.TextBox();
            splitBrowser = new System.Windows.Forms.SplitContainer();
            tableToolbar = new System.Windows.Forms.FlowLayoutPanel();
            txtRowFilter = new System.Windows.Forms.TextBox();
            lblWhere = new System.Windows.Forms.Label();
            txtWhereFilter = new System.Windows.Forms.TextBox();
            btnApplyWhere = new System.Windows.Forms.Button();
            btnRefreshTable = new System.Windows.Forms.Button();
            btnExportCsv = new System.Windows.Forms.Button();
            tabHeaderFill = new System.Windows.Forms.Panel();
            gridRows = new BufferedTableGrid();
            tableInfoPanel = new System.Windows.Forms.Panel();
            lblTableInfo = new System.Windows.Forms.Label();
            btnLoadAllRows = new System.Windows.Forms.Button();
            btnLoadMoreRows = new System.Windows.Forms.Button();
            actionPanel = new System.Windows.Forms.FlowLayoutPanel();
            btnAddRow = new System.Windows.Forms.Button();
            btnDeleteRow = new System.Windows.Forms.Button();
            btnCommit = new System.Windows.Forms.Button();
            btnRollback = new System.Windows.Forms.Button();
            btnEnableEditing = new System.Windows.Forms.Button();
            tabTableView = new System.Windows.Forms.TabControl();
            tabData = new System.Windows.Forms.TabPage();
            tabColumns = new System.Windows.Forms.TabPage();
            tabConstraints = new System.Windows.Forms.TabPage();
            tabTriggers = new System.Windows.Forms.TabPage();
            tabIndexes = new System.Windows.Forms.TabPage();
            tabDetails = new System.Windows.Forms.TabPage();
            gridConstraints = new System.Windows.Forms.DataGridView();
            gridTriggers = new System.Windows.Forms.DataGridView();
            gridIndexes = new System.Windows.Forms.DataGridView();
            gridTableDetails = new System.Windows.Forms.DataGridView();
            gridColumns = new System.Windows.Forms.DataGridView();
            ((System.ComponentModel.ISupportInitialize)splitBrowser).BeginInit();
            splitBrowser.Panel1.SuspendLayout();
            splitBrowser.Panel2.SuspendLayout();
            splitBrowser.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)gridRows).BeginInit();
            ((System.ComponentModel.ISupportInitialize)gridConstraints).BeginInit();
            ((System.ComponentModel.ISupportInitialize)gridTriggers).BeginInit();
            ((System.ComponentModel.ISupportInitialize)gridIndexes).BeginInit();
            ((System.ComponentModel.ISupportInitialize)gridTableDetails).BeginInit();
            ((System.ComponentModel.ISupportInitialize)gridColumns).BeginInit();
            tabTableView.SuspendLayout();
            tabData.SuspendLayout();
            tabColumns.SuspendLayout();
            tabConstraints.SuspendLayout();
            tabTriggers.SuspendLayout();
            tabIndexes.SuspendLayout();
            tabDetails.SuspendLayout();
            actionPanel.SuspendLayout();
            SuspendLayout();

            lblStatus.BackColor = System.Drawing.Color.Green;
            lblStatus.Font = new System.Drawing.Font("Arial", 10F, System.Drawing.FontStyle.Bold);
            lblStatus.ForeColor = System.Drawing.Color.Black;
            lblStatus.Location = new System.Drawing.Point(10, 30);
            lblStatus.Name = "lblStatus";
            lblStatus.Size = new System.Drawing.Size(150, 30);
            lblStatus.TabIndex = 0;
            lblStatus.Text = "Disconnected";
            lblStatus.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;

            lblTableSummary.Anchor = System.Windows.Forms.AnchorStyles.Top
                | System.Windows.Forms.AnchorStyles.Left
                | System.Windows.Forms.AnchorStyles.Right;
            lblTableSummary.AutoEllipsis = true;
            lblTableSummary.Location = new System.Drawing.Point(180, 30);
            lblTableSummary.Name = "lblTableSummary";
            lblTableSummary.Padding = new System.Windows.Forms.Padding(8, 0, 0, 0);
            lblTableSummary.Size = new System.Drawing.Size(990, 30);
            lblTableSummary.TabIndex = 1;
            lblTableSummary.Text = "Select a table to inspect its data and metadata.";
            lblTableSummary.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;

            txtSearch.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left;
            txtSearch.Location = new System.Drawing.Point(10, 64);
            txtSearch.Name = "txtSearch";
            txtSearch.PlaceholderText = "Search tables...";
            txtSearch.Size = new System.Drawing.Size(250, 23);
            txtSearch.TabIndex = 1;
            txtSearch.TextChanged += TxtSearch_TextChanged;

            splitBrowser.Anchor = System.Windows.Forms.AnchorStyles.Top
                | System.Windows.Forms.AnchorStyles.Bottom
                | System.Windows.Forms.AnchorStyles.Left
                | System.Windows.Forms.AnchorStyles.Right;
            splitBrowser.Location = new System.Drawing.Point(10, 100);
            splitBrowser.Name = "splitBrowser";
            splitBrowser.Panel1.Controls.Add(lstTables);
            splitBrowser.Panel1.Controls.Add(tableSortPanel);
            splitBrowser.Panel1MinSize = 160;
            splitBrowser.Panel2.Controls.Add(tabTableView);
            splitBrowser.Panel2.Controls.Add(tabHeaderFill);
            splitBrowser.Size = new System.Drawing.Size(1160, 642);
            splitBrowser.SplitterDistance = 250;
            splitBrowser.TabIndex = 2;

            lstTables.Dock = System.Windows.Forms.DockStyle.Fill;
            lstTables.FormattingEnabled = true;
            lstTables.ItemHeight = 15;
            lstTables.Name = "lstTables";
            lstTables.TabIndex = 0;

            tableSortPanel.Controls.Add(cmbTableSort);
            tableSortPanel.Controls.Add(lblTableSort);
            tableSortPanel.Dock = System.Windows.Forms.DockStyle.Top;
            tableSortPanel.Height = 30;
            tableSortPanel.Name = "tableSortPanel";
            tableSortPanel.Padding = new System.Windows.Forms.Padding(0, 0, 0, 5);

            lblTableSort.Dock = System.Windows.Forms.DockStyle.Left;
            lblTableSort.Name = "lblTableSort";
            lblTableSort.Size = new System.Drawing.Size(50, 25);
            lblTableSort.Text = "Sort by:";
            lblTableSort.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;

            cmbTableSort.Dock = System.Windows.Forms.DockStyle.Fill;
            cmbTableSort.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            cmbTableSort.Name = "cmbTableSort";
            cmbTableSort.AccessibleName = "Sort tables";
            cmbTableSort.TabIndex = 0;

            tableToolbar.Controls.Add(txtRowFilter);
            tableToolbar.Controls.Add(lblWhere);
            tableToolbar.Controls.Add(txtWhereFilter);
            tableToolbar.Controls.Add(btnApplyWhere);
            tableToolbar.Controls.Add(btnRefreshTable);
            tableToolbar.Controls.Add(btnExportCsv);
            tableToolbar.Dock = System.Windows.Forms.DockStyle.None;
            tableToolbar.FlowDirection = System.Windows.Forms.FlowDirection.LeftToRight;
            tableToolbar.Anchor = System.Windows.Forms.AnchorStyles.Top
                | System.Windows.Forms.AnchorStyles.Left
                | System.Windows.Forms.AnchorStyles.Right;
            tableToolbar.Location = new System.Drawing.Point(270, 60);
            tableToolbar.Name = "tableToolbar";
            tableToolbar.Padding = new System.Windows.Forms.Padding(4);
            tableToolbar.Size = new System.Drawing.Size(900, 36);
            tableToolbar.TabIndex = 0;
            tableToolbar.WrapContents = false;

            txtRowFilter.Margin = new System.Windows.Forms.Padding(2, 3, 8, 3);
            txtRowFilter.Name = "txtRowFilter";
            txtRowFilter.PlaceholderText = "Filter text columns...";
            txtRowFilter.Size = new System.Drawing.Size(180, 23);
            txtRowFilter.TabIndex = 0;

            lblWhere.AutoSize = true;
            lblWhere.Margin = new System.Windows.Forms.Padding(2, 7, 2, 2);
            lblWhere.Name = "lblWhere";
            lblWhere.Size = new System.Drawing.Size(100, 15);
            lblWhere.TabIndex = 1;
            lblWhere.Text = "WHERE / ORDER BY";

            txtWhereFilter.Margin = new System.Windows.Forms.Padding(2, 3, 5, 3);
            txtWhereFilter.Name = "txtWhereFilter";
            txtWhereFilter.PlaceholderText = "STATUS = 'OPEN' ORDER BY TIME DESC";
            txtWhereFilter.Size = new System.Drawing.Size(300, 23);
            txtWhereFilter.TabIndex = 2;

            btnApplyWhere.Margin = new System.Windows.Forms.Padding(2);
            btnApplyWhere.Enabled = false;
            btnApplyWhere.Name = "btnApplyWhere";
            btnApplyWhere.Size = new System.Drawing.Size(80, 28);
            btnApplyWhere.TabIndex = 3;
            btnApplyWhere.Text = "Apply";
            btnApplyWhere.UseVisualStyleBackColor = true;

            btnRefreshTable.Margin = new System.Windows.Forms.Padding(2);
            btnRefreshTable.Enabled = false;
            btnRefreshTable.Name = "btnRefreshTable";
            btnRefreshTable.Size = new System.Drawing.Size(90, 28);
            btnRefreshTable.TabIndex = 4;
            btnRefreshTable.Text = "Refresh";
            btnRefreshTable.UseVisualStyleBackColor = true;

            btnExportCsv.Margin = new System.Windows.Forms.Padding(2);
            btnExportCsv.Enabled = false;
            btnExportCsv.Name = "btnExportCsv";
            btnExportCsv.Size = new System.Drawing.Size(100, 28);
            btnExportCsv.TabIndex = 5;
            btnExportCsv.Text = "Export CSV";
            btnExportCsv.UseVisualStyleBackColor = true;

            tabHeaderFill.Name = "tabHeaderFill";
            tabHeaderFill.Visible = false;

            gridRows.AllowUserToAddRows = false;
            gridRows.AllowUserToDeleteRows = false;
            gridRows.AlternatingRowsDefaultCellStyle.BackColor = System.Drawing.Color.FromArgb(245, 245, 245);
            gridRows.AutoSizeColumnsMode = System.Windows.Forms.DataGridViewAutoSizeColumnsMode.None;
            gridRows.CellBorderStyle = System.Windows.Forms.DataGridViewCellBorderStyle.Single;
            gridRows.ColumnHeadersDefaultCellStyle.Font =
                new System.Drawing.Font(gridRows.Font, System.Drawing.FontStyle.Bold);
            gridRows.DefaultCellStyle.NullValue = "NULL";
            gridRows.Dock = System.Windows.Forms.DockStyle.Fill;
            gridRows.EditMode = System.Windows.Forms.DataGridViewEditMode.EditOnEnter;
            gridRows.MultiSelect = false;
            gridRows.Name = "gridRows";
            gridRows.RowHeadersWidth = 24;
            gridRows.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.CellSelect;
            gridRows.TabIndex = 0;

            tableInfoPanel.Dock = System.Windows.Forms.DockStyle.Top;
            tableInfoPanel.Name = "tableInfoPanel";
            tableInfoPanel.Size = new System.Drawing.Size(906, 32);

            tabData.Controls.Add(gridRows);
            tabData.Controls.Add(actionPanel);
            tabData.Controls.Add(tableInfoPanel);
            tabData.Location = new System.Drawing.Point(4, 24);
            tabData.Name = "tabData";
            tabData.Padding = new System.Windows.Forms.Padding(3);
            tabData.Size = new System.Drawing.Size(898, 603);
            tabData.TabIndex = 0;
            tabData.Text = "Data";
            tabData.UseVisualStyleBackColor = true;

            tabConstraints.Controls.Add(gridConstraints);
            tabConstraints.Location = new System.Drawing.Point(4, 24);
            tabConstraints.Name = "tabConstraints";
            tabConstraints.Padding = new System.Windows.Forms.Padding(3);
            tabConstraints.Size = new System.Drawing.Size(898, 603);
            tabConstraints.TabIndex = 2;
            tabConstraints.Text = "Constraints";
            tabConstraints.UseVisualStyleBackColor = true;

            tabTriggers.Controls.Add(gridTriggers);
            tabTriggers.Location = new System.Drawing.Point(4, 24);
            tabTriggers.Name = "tabTriggers";
            tabTriggers.Padding = new System.Windows.Forms.Padding(3);
            tabTriggers.Size = new System.Drawing.Size(898, 603);
            tabTriggers.TabIndex = 3;
            tabTriggers.Text = "Triggers";
            tabTriggers.UseVisualStyleBackColor = true;

            tabIndexes.Controls.Add(gridIndexes);
            tabIndexes.Location = new System.Drawing.Point(4, 24);
            tabIndexes.Name = "tabIndexes";
            tabIndexes.Padding = new System.Windows.Forms.Padding(3);
            tabIndexes.Size = new System.Drawing.Size(898, 603);
            tabIndexes.TabIndex = 4;
            tabIndexes.Text = "Indexes";
            tabIndexes.UseVisualStyleBackColor = true;

            tabDetails.Controls.Add(gridTableDetails);
            tabDetails.Location = new System.Drawing.Point(4, 24);
            tabDetails.Name = "tabDetails";
            tabDetails.Padding = new System.Windows.Forms.Padding(3);
            tabDetails.Size = new System.Drawing.Size(898, 603);
            tabDetails.TabIndex = 5;
            tabDetails.Text = "Details";
            tabDetails.UseVisualStyleBackColor = true;

            tabColumns.Controls.Add(gridColumns);
            tabColumns.Location = new System.Drawing.Point(4, 24);
            tabColumns.Name = "tabColumns";
            tabColumns.Padding = new System.Windows.Forms.Padding(3);
            tabColumns.Size = new System.Drawing.Size(898, 603);
            tabColumns.TabIndex = 1;
            tabColumns.Text = "Columns";
            tabColumns.UseVisualStyleBackColor = true;

            tabTableView.Controls.Add(tabData);
            tabTableView.Controls.Add(tabColumns);
            tabTableView.Controls.Add(tabConstraints);
            tabTableView.Controls.Add(tabTriggers);
            tabTableView.Controls.Add(tabIndexes);
            tabTableView.Controls.Add(tabDetails);
            tabTableView.Dock = System.Windows.Forms.DockStyle.Fill;
            tabTableView.DrawMode = System.Windows.Forms.TabDrawMode.OwnerDrawFixed;
            tabTableView.ItemSize = new System.Drawing.Size(110, 26);
            tabTableView.Location = new System.Drawing.Point(0, 0);
            tabTableView.Name = "tabTableView";
            tabTableView.SelectedIndex = 0;
            tabTableView.TabIndex = 0;

            ConfigureMetadataGrid(gridConstraints, "gridConstraints");
            ConfigureMetadataGrid(gridColumns, "gridColumns");
            ConfigureMetadataGrid(gridTriggers, "gridTriggers");
            ConfigureMetadataGrid(gridIndexes, "gridIndexes");
            ConfigureMetadataGrid(gridTableDetails, "gridTableDetails");

            tableInfoPanel.Controls.Add(btnLoadAllRows);
            tableInfoPanel.Controls.Add(btnLoadMoreRows);
            tableInfoPanel.Controls.Add(lblTableInfo);

            lblTableInfo.Dock = System.Windows.Forms.DockStyle.Fill;
            lblTableInfo.Name = "lblTableInfo";
            lblTableInfo.Padding = new System.Windows.Forms.Padding(4, 0, 0, 0);
            lblTableInfo.Size = new System.Drawing.Size(790, 32);
            lblTableInfo.TabIndex = 1;
            lblTableInfo.Text = "Select a table to view its columns and rows.";
            lblTableInfo.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;

            btnLoadAllRows.Dock = System.Windows.Forms.DockStyle.Right;
            btnLoadAllRows.Enabled = false;
            btnLoadAllRows.Name = "btnLoadAllRows";
            btnLoadAllRows.Size = new System.Drawing.Size(116, 32);
            btnLoadAllRows.TabIndex = 2;
            btnLoadAllRows.Text = "Load all rows";
            btnLoadAllRows.UseVisualStyleBackColor = true;
            btnLoadAllRows.Visible = false;

            btnLoadMoreRows.Dock = System.Windows.Forms.DockStyle.Right;
            btnLoadMoreRows.Enabled = false;
            btnLoadMoreRows.Name = "btnLoadMoreRows";
            btnLoadMoreRows.Size = new System.Drawing.Size(116, 32);
            btnLoadMoreRows.TabIndex = 3;
            btnLoadMoreRows.Text = "Load more rows";
            btnLoadMoreRows.UseVisualStyleBackColor = true;
            btnLoadMoreRows.Visible = false;

            actionPanel.Controls.Add(btnRollback);
            actionPanel.Controls.Add(btnCommit);
            actionPanel.Controls.Add(btnDeleteRow);
            actionPanel.Controls.Add(btnAddRow);
            actionPanel.Controls.Add(btnEnableEditing);
            actionPanel.Dock = System.Windows.Forms.DockStyle.Bottom;
            actionPanel.FlowDirection = System.Windows.Forms.FlowDirection.RightToLeft;
            actionPanel.Name = "actionPanel";
            actionPanel.Padding = new System.Windows.Forms.Padding(4);
            actionPanel.Size = new System.Drawing.Size(906, 44);
            actionPanel.TabIndex = 2;
            actionPanel.WrapContents = false;

            btnAddRow.Enabled = false;
            btnAddRow.Name = "btnAddRow";
            btnAddRow.Size = new System.Drawing.Size(100, 30);
            btnAddRow.TabIndex = 3;
            btnAddRow.Text = "Add row";
            btnAddRow.UseVisualStyleBackColor = true;

            btnDeleteRow.Enabled = false;
            btnDeleteRow.Name = "btnDeleteRow";
            btnDeleteRow.Size = new System.Drawing.Size(100, 30);
            btnDeleteRow.TabIndex = 4;
            btnDeleteRow.Text = "Delete row";
            btnDeleteRow.UseVisualStyleBackColor = true;

            btnRollback.Enabled = false;
            btnRollback.Name = "btnRollback";
            btnRollback.Size = new System.Drawing.Size(110, 30);
            btnRollback.TabIndex = 0;
            btnRollback.Text = "Rollback";
            btnRollback.UseVisualStyleBackColor = true;

            btnCommit.Enabled = false;
            btnCommit.Name = "btnCommit";
            btnCommit.Size = new System.Drawing.Size(110, 30);
            btnCommit.TabIndex = 1;
            btnCommit.Text = "Commit";
            btnCommit.UseVisualStyleBackColor = true;

            btnEnableEditing.Name = "btnEnableEditing";
            btnEnableEditing.Size = new System.Drawing.Size(190, 30);
            btnEnableEditing.TabIndex = 2;
            btnEnableEditing.Text = "Enable editing anyway";
            btnEnableEditing.UseVisualStyleBackColor = true;

            btnEnableEditing.Visible = false;

            AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            ClientSize = new System.Drawing.Size(1180, 776);
            FormBorderStyle = System.Windows.Forms.FormBorderStyle.Sizable;
            MaximizeBox = true;
            Controls.Add(splitBrowser);
            Controls.Add(tableToolbar);
            Controls.Add(txtSearch);
            Controls.Add(lblTableSummary);
            Controls.Add(lblStatus);
            MinimumSize = new System.Drawing.Size(800, 530);
            Name = "DatabaseBrowserForm";
            StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            Text = "Oraclover";
            splitBrowser.Panel1.ResumeLayout(false);
            splitBrowser.Panel2.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)splitBrowser).EndInit();
            splitBrowser.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)gridRows).EndInit();
            ((System.ComponentModel.ISupportInitialize)gridConstraints).EndInit();
            ((System.ComponentModel.ISupportInitialize)gridTriggers).EndInit();
            ((System.ComponentModel.ISupportInitialize)gridIndexes).EndInit();
            ((System.ComponentModel.ISupportInitialize)gridTableDetails).EndInit();
            ((System.ComponentModel.ISupportInitialize)gridColumns).EndInit();
            tabTableView.ResumeLayout(false);
            tabData.ResumeLayout(false);
            tabColumns.ResumeLayout(false);
            tabConstraints.ResumeLayout(false);
            tabTriggers.ResumeLayout(false);
            tabIndexes.ResumeLayout(false);
            tabDetails.ResumeLayout(false);
            actionPanel.ResumeLayout(false);
            ResumeLayout(false);
            PerformLayout();
        }

        private static void ConfigureMetadataGrid(
            System.Windows.Forms.DataGridView grid,
            string name)
        {
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AutoSizeColumnsMode =
                System.Windows.Forms.DataGridViewAutoSizeColumnsMode.DisplayedCells;
            grid.Dock = System.Windows.Forms.DockStyle.Fill;
            grid.Name = name;
            grid.ReadOnly = true;
            grid.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.FullRowSelect;
        }

        private void TxtSearch_TextChanged(object? sender, System.EventArgs e)
        {
            RebuildTableList();
        }
    }
}

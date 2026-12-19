#nullable enable

namespace Oraclover
{
    partial class DatabaseBrowserForm
    {
        private System.ComponentModel.IContainer? components = null;
        private System.Windows.Forms.ListBox lstTables = null!;
        private System.Windows.Forms.Label lblStatus = null!;
        private System.Windows.Forms.TextBox txtSearch = null!;
        private System.Windows.Forms.SplitContainer splitBrowser = null!;
        private System.Windows.Forms.DataGridView gridRows = null!;
        private System.Windows.Forms.Label lblTableInfo = null!;
        private System.Windows.Forms.FlowLayoutPanel actionPanel = null!;
        private System.Windows.Forms.Button btnCommit = null!;
        private System.Windows.Forms.Button btnRollback = null!;
        private System.Windows.Forms.Button btnEnableEditing = null!;
        private System.Windows.Forms.TabControl tabTableView = null!;
        private System.Windows.Forms.TabPage tabData = null!;
        private System.Windows.Forms.TabPage tabConstraints = null!;
        private System.Windows.Forms.TabPage tabTriggers = null!;
        private System.Windows.Forms.TabPage tabIndexes = null!;
        private System.Windows.Forms.TabPage tabDetails = null!;
        private System.Windows.Forms.DataGridView gridConstraints = null!;
        private System.Windows.Forms.DataGridView gridTriggers = null!;
        private System.Windows.Forms.DataGridView gridIndexes = null!;
        private System.Windows.Forms.DataGridView gridTableDetails = null!;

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
            lblStatus = new System.Windows.Forms.Label();
            txtSearch = new System.Windows.Forms.TextBox();
            splitBrowser = new System.Windows.Forms.SplitContainer();
            gridRows = new System.Windows.Forms.DataGridView();
            lblTableInfo = new System.Windows.Forms.Label();
            actionPanel = new System.Windows.Forms.FlowLayoutPanel();
            btnCommit = new System.Windows.Forms.Button();
            btnRollback = new System.Windows.Forms.Button();
            btnEnableEditing = new System.Windows.Forms.Button();
            tabTableView = new System.Windows.Forms.TabControl();
            tabData = new System.Windows.Forms.TabPage();
            tabConstraints = new System.Windows.Forms.TabPage();
            tabTriggers = new System.Windows.Forms.TabPage();
            tabIndexes = new System.Windows.Forms.TabPage();
            tabDetails = new System.Windows.Forms.TabPage();
            gridConstraints = new System.Windows.Forms.DataGridView();
            gridTriggers = new System.Windows.Forms.DataGridView();
            gridIndexes = new System.Windows.Forms.DataGridView();
            gridTableDetails = new System.Windows.Forms.DataGridView();
            ((System.ComponentModel.ISupportInitialize)splitBrowser).BeginInit();
            splitBrowser.Panel1.SuspendLayout();
            splitBrowser.Panel2.SuspendLayout();
            splitBrowser.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)gridRows).BeginInit();
            ((System.ComponentModel.ISupportInitialize)gridConstraints).BeginInit();
            ((System.ComponentModel.ISupportInitialize)gridTriggers).BeginInit();
            ((System.ComponentModel.ISupportInitialize)gridIndexes).BeginInit();
            ((System.ComponentModel.ISupportInitialize)gridTableDetails).BeginInit();
            tabTableView.SuspendLayout();
            tabData.SuspendLayout();
            tabConstraints.SuspendLayout();
            tabTriggers.SuspendLayout();
            tabIndexes.SuspendLayout();
            tabDetails.SuspendLayout();
            actionPanel.SuspendLayout();
            SuspendLayout();

            lblStatus.BackColor = System.Drawing.Color.Green;
            lblStatus.Font = new System.Drawing.Font("Arial", 10F, System.Drawing.FontStyle.Bold);
            lblStatus.ForeColor = System.Drawing.Color.Black;
            lblStatus.Location = new System.Drawing.Point(10, 34);
            lblStatus.Name = "lblStatus";
            lblStatus.Size = new System.Drawing.Size(150, 30);
            lblStatus.TabIndex = 0;
            lblStatus.Text = "Disconnected";
            lblStatus.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;

            txtSearch.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left;
            txtSearch.Location = new System.Drawing.Point(10, 70);
            txtSearch.Name = "txtSearch";
            txtSearch.PlaceholderText = "Search tables...";
            txtSearch.Size = new System.Drawing.Size(250, 23);
            txtSearch.TabIndex = 1;
            txtSearch.TextChanged += TxtSearch_TextChanged;

            splitBrowser.Anchor = System.Windows.Forms.AnchorStyles.Top
                | System.Windows.Forms.AnchorStyles.Bottom
                | System.Windows.Forms.AnchorStyles.Left
                | System.Windows.Forms.AnchorStyles.Right;
            splitBrowser.Location = new System.Drawing.Point(10, 104);
            splitBrowser.Name = "splitBrowser";
            splitBrowser.Panel1.Controls.Add(lstTables);
            splitBrowser.Panel1MinSize = 160;
            splitBrowser.Panel2.Controls.Add(tabTableView);
            splitBrowser.Size = new System.Drawing.Size(1160, 638);
            splitBrowser.SplitterDistance = 250;
            splitBrowser.TabIndex = 2;

            lstTables.Dock = System.Windows.Forms.DockStyle.Fill;
            lstTables.FormattingEnabled = true;
            lstTables.ItemHeight = 15;
            lstTables.Name = "lstTables";
            lstTables.TabIndex = 0;

            gridRows.AllowUserToAddRows = false;
            gridRows.AllowUserToDeleteRows = false;
            gridRows.AlternatingRowsDefaultCellStyle.BackColor = System.Drawing.Color.FromArgb(245, 245, 245);
            gridRows.AutoSizeColumnsMode = System.Windows.Forms.DataGridViewAutoSizeColumnsMode.DisplayedCells;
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

            tabData.Controls.Add(gridRows);
            tabData.Controls.Add(actionPanel);
            tabData.Controls.Add(lblTableInfo);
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
            tabConstraints.TabIndex = 1;
            tabConstraints.Text = "Constraints";
            tabConstraints.UseVisualStyleBackColor = true;

            tabTriggers.Controls.Add(gridTriggers);
            tabTriggers.Location = new System.Drawing.Point(4, 24);
            tabTriggers.Name = "tabTriggers";
            tabTriggers.Padding = new System.Windows.Forms.Padding(3);
            tabTriggers.Size = new System.Drawing.Size(898, 603);
            tabTriggers.TabIndex = 2;
            tabTriggers.Text = "Triggers";
            tabTriggers.UseVisualStyleBackColor = true;

            tabIndexes.Controls.Add(gridIndexes);
            tabIndexes.Location = new System.Drawing.Point(4, 24);
            tabIndexes.Name = "tabIndexes";
            tabIndexes.Padding = new System.Windows.Forms.Padding(3);
            tabIndexes.Size = new System.Drawing.Size(898, 603);
            tabIndexes.TabIndex = 3;
            tabIndexes.Text = "Indexes";
            tabIndexes.UseVisualStyleBackColor = true;

            tabDetails.Controls.Add(gridTableDetails);
            tabDetails.Location = new System.Drawing.Point(4, 24);
            tabDetails.Name = "tabDetails";
            tabDetails.Padding = new System.Windows.Forms.Padding(3);
            tabDetails.Size = new System.Drawing.Size(898, 603);
            tabDetails.TabIndex = 4;
            tabDetails.Text = "Details";
            tabDetails.UseVisualStyleBackColor = true;

            tabTableView.Controls.Add(tabData);
            tabTableView.Controls.Add(tabConstraints);
            tabTableView.Controls.Add(tabTriggers);
            tabTableView.Controls.Add(tabIndexes);
            tabTableView.Controls.Add(tabDetails);
            tabTableView.Dock = System.Windows.Forms.DockStyle.Fill;
            tabTableView.Location = new System.Drawing.Point(0, 0);
            tabTableView.Name = "tabTableView";
            tabTableView.SelectedIndex = 0;
            tabTableView.TabIndex = 0;

            ConfigureMetadataGrid(gridConstraints, "gridConstraints");
            ConfigureMetadataGrid(gridTriggers, "gridTriggers");
            ConfigureMetadataGrid(gridIndexes, "gridIndexes");
            ConfigureMetadataGrid(gridTableDetails, "gridTableDetails");

            lblTableInfo.Dock = System.Windows.Forms.DockStyle.Top;
            lblTableInfo.Name = "lblTableInfo";
            lblTableInfo.Padding = new System.Windows.Forms.Padding(4, 0, 0, 0);
            lblTableInfo.Size = new System.Drawing.Size(906, 28);
            lblTableInfo.TabIndex = 1;
            lblTableInfo.Text = "Select a table to view its columns and rows.";
            lblTableInfo.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;

            actionPanel.Controls.Add(btnRollback);
            actionPanel.Controls.Add(btnCommit);
            actionPanel.Controls.Add(btnEnableEditing);
            actionPanel.Dock = System.Windows.Forms.DockStyle.Bottom;
            actionPanel.FlowDirection = System.Windows.Forms.FlowDirection.RightToLeft;
            actionPanel.Name = "actionPanel";
            actionPanel.Padding = new System.Windows.Forms.Padding(4);
            actionPanel.Size = new System.Drawing.Size(906, 44);
            actionPanel.TabIndex = 2;
            actionPanel.WrapContents = false;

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
            Controls.Add(splitBrowser);
            Controls.Add(txtSearch);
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
            tabTableView.ResumeLayout(false);
            tabData.ResumeLayout(false);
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
            string searchText = txtSearch.Text.Trim();
            lstTables.BeginUpdate();
            lstTables.Items.Clear();

            foreach (string table in allTables)
            {
                if (table.Contains(searchText, System.StringComparison.OrdinalIgnoreCase))
                {
                    lstTables.Items.Add(table);
                }
            }

            lstTables.EndUpdate();
            RestoreTableSelection();
        }
    }
}

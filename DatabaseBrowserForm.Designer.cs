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
            ((System.ComponentModel.ISupportInitialize)splitBrowser).BeginInit();
            splitBrowser.Panel1.SuspendLayout();
            splitBrowser.Panel2.SuspendLayout();
            splitBrowser.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)gridRows).BeginInit();
            actionPanel.SuspendLayout();
            SuspendLayout();

            lblStatus.BackColor = System.Drawing.Color.Green;
            lblStatus.Font = new System.Drawing.Font("Arial", 10F, System.Drawing.FontStyle.Bold);
            lblStatus.ForeColor = System.Drawing.Color.Black;
            lblStatus.Location = new System.Drawing.Point(10, 10);
            lblStatus.Name = "lblStatus";
            lblStatus.Size = new System.Drawing.Size(150, 30);
            lblStatus.TabIndex = 0;
            lblStatus.Text = "Disconnected";
            lblStatus.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;

            txtSearch.Anchor = System.Windows.Forms.AnchorStyles.Top | System.Windows.Forms.AnchorStyles.Left;
            txtSearch.Location = new System.Drawing.Point(10, 48);
            txtSearch.Name = "txtSearch";
            txtSearch.PlaceholderText = "Search tables...";
            txtSearch.Size = new System.Drawing.Size(250, 23);
            txtSearch.TabIndex = 1;
            txtSearch.TextChanged += TxtSearch_TextChanged;

            splitBrowser.Anchor = System.Windows.Forms.AnchorStyles.Top
                | System.Windows.Forms.AnchorStyles.Bottom
                | System.Windows.Forms.AnchorStyles.Left
                | System.Windows.Forms.AnchorStyles.Right;
            splitBrowser.Location = new System.Drawing.Point(10, 82);
            splitBrowser.Name = "splitBrowser";
            splitBrowser.Panel1.Controls.Add(lstTables);
            splitBrowser.Panel1MinSize = 160;
            splitBrowser.Panel2.Controls.Add(gridRows);
            splitBrowser.Panel2.Controls.Add(actionPanel);
            splitBrowser.Panel2.Controls.Add(lblTableInfo);
            splitBrowser.Size = new System.Drawing.Size(1160, 660);
            splitBrowser.SplitterDistance = 250;
            splitBrowser.TabIndex = 2;

            lstTables.Dock = System.Windows.Forms.DockStyle.Fill;
            lstTables.FormattingEnabled = true;
            lstTables.ItemHeight = 15;
            lstTables.Name = "lstTables";
            lstTables.TabIndex = 0;

            gridRows.AllowUserToAddRows = false;
            gridRows.AllowUserToDeleteRows = false;
            gridRows.AutoSizeColumnsMode = System.Windows.Forms.DataGridViewAutoSizeColumnsMode.DisplayedCells;
            gridRows.CellBorderStyle = System.Windows.Forms.DataGridViewCellBorderStyle.Single;
            gridRows.Dock = System.Windows.Forms.DockStyle.Fill;
            gridRows.EditMode = System.Windows.Forms.DataGridViewEditMode.EditOnEnter;
            gridRows.MultiSelect = false;
            gridRows.Name = "gridRows";
            gridRows.RowHeadersWidth = 24;
            gridRows.SelectionMode = System.Windows.Forms.DataGridViewSelectionMode.CellSelect;
            gridRows.TabIndex = 0;

            lblTableInfo.Dock = System.Windows.Forms.DockStyle.Top;
            lblTableInfo.Name = "lblTableInfo";
            lblTableInfo.Padding = new System.Windows.Forms.Padding(4, 0, 0, 0);
            lblTableInfo.Size = new System.Drawing.Size(906, 28);
            lblTableInfo.TabIndex = 1;
            lblTableInfo.Text = "Select a table to view its columns and rows.";
            lblTableInfo.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;

            actionPanel.Controls.Add(btnRollback);
            actionPanel.Controls.Add(btnCommit);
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

            AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            ClientSize = new System.Drawing.Size(1180, 752);
            Controls.Add(splitBrowser);
            Controls.Add(txtSearch);
            Controls.Add(lblStatus);
            MinimumSize = new System.Drawing.Size(800, 500);
            Name = "DatabaseBrowserForm";
            StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            Text = "Oraclover";
            splitBrowser.Panel1.ResumeLayout(false);
            splitBrowser.Panel2.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)splitBrowser).EndInit();
            splitBrowser.ResumeLayout(false);
            ((System.ComponentModel.ISupportInitialize)gridRows).EndInit();
            actionPanel.ResumeLayout(false);
            ResumeLayout(false);
            PerformLayout();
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

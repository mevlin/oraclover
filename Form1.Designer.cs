namespace Oraclover
{
    partial class Form1
    {
        private System.ComponentModel.IContainer components = null;
        private System.Windows.Forms.ListBox lstTables;
        private System.Windows.Forms.DataGridView dataGridView1;
        private System.Windows.Forms.Button btnConnect;
        private System.Windows.Forms.SplitContainer splitContainer1;
        private System.Windows.Forms.Label lblStatus;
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
            SuspendLayout();

            AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            ClientSize = new System.Drawing.Size(800, 600);
            StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;


            // Connection status
            lblStatus = new System.Windows.Forms.Label();

            lblStatus.BackColor = System.Drawing.Color.Green;
            lblStatus.ForeColor = System.Drawing.Color.Black;
            lblStatus.Location = new System.Drawing.Point(5, 5);
            lblStatus.Size = new System.Drawing.Size(150, 30);
            lblStatus.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
            lblStatus.Font = new System.Drawing.Font("Arial", 10, System.Drawing.FontStyle.Bold);

            this.Controls.Add(lblStatus);


            // Tables list
            lstTables = new System.Windows.Forms.ListBox();
            
            lstTables.Location = new System.Drawing.Point(5, 70);
            lstTables.Size = new System.Drawing.Size(200, 545);
            lstTables.Anchor = System.Windows.Forms.AnchorStyles.Top | 
                               System.Windows.Forms.AnchorStyles.Left | 
                               System.Windows.Forms.AnchorStyles.Bottom;
            
            this.Controls.Add(lstTables);

            
            // Search bar
            System.Windows.Forms.TextBox txtSearch = new System.Windows.Forms.TextBox();
            
            txtSearch.Location = new System.Drawing.Point(5, 40);
            txtSearch.Size = new System.Drawing.Size(200, 25);
            txtSearch.PlaceholderText = "Search tables...";
            txtSearch.TextChanged += TxtSearch_TextChanged;
            
            this.Controls.Add(txtSearch);


            ResumeLayout(false);
        }

        private void TxtSearch_TextChanged(object sender, EventArgs e)
        {
            TextBox searchBox = (TextBox)sender;
            string searchText = searchBox.Text.ToUpper();
            
            lstTables.Items.Clear();
            
            foreach (string table in allTables)
            {
                if (table.Contains(searchText))
                {
                    lstTables.Items.Add(table);
                }
            }
        }
    }
}
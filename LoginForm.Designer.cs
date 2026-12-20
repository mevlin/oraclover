namespace Oraclover
{
    partial class LoginForm
    {
        private System.ComponentModel.IContainer components = null;
        private System.Windows.Forms.Label lblUsername;
        private System.Windows.Forms.Label lblPassword;
        private System.Windows.Forms.Label lblTns;
        private System.Windows.Forms.Label lblPort;
        private System.Windows.Forms.Label lblService;
        private System.Windows.Forms.TextBox txtUsername;
        private System.Windows.Forms.TextBox txtPassword;
        private System.Windows.Forms.TextBox txtAddress;
        private System.Windows.Forms.TextBox txtPort;
        private System.Windows.Forms.TextBox txtService;
        private System.Windows.Forms.CheckBox chkRequireTcps;
        private System.Windows.Forms.Button btnLogin;
        private System.Windows.Forms.Button btnCancel;
        private System.Windows.Forms.Button btnTheme;

        protected override void Dispose(bool disposing)
        {
            if (disposing && components != null)
            {
                components.Dispose();
            }

            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            lblUsername = new System.Windows.Forms.Label();
            lblPassword = new System.Windows.Forms.Label();
            lblTns = new System.Windows.Forms.Label();
            lblPort = new System.Windows.Forms.Label();
            lblService = new System.Windows.Forms.Label();
            txtUsername = new System.Windows.Forms.TextBox();
            txtPassword = new System.Windows.Forms.TextBox();
            txtAddress = new System.Windows.Forms.TextBox();
            txtPort = new System.Windows.Forms.TextBox();
            txtService = new System.Windows.Forms.TextBox();
            chkRequireTcps = new System.Windows.Forms.CheckBox();
            btnLogin = new System.Windows.Forms.Button();
            btnCancel = new System.Windows.Forms.Button();
            btnTheme = new System.Windows.Forms.Button();
            SuspendLayout();

            // lblUsername
            lblUsername.AutoSize = true;
            lblUsername.Location = new System.Drawing.Point(25, 30);
            lblUsername.Name = "lblUsername";
            lblUsername.Size = new System.Drawing.Size(90, 25);
            lblUsername.Text = "Username:";

            // txtUsername
            txtUsername.Anchor = System.Windows.Forms.AnchorStyles.Top
                | System.Windows.Forms.AnchorStyles.Left
                | System.Windows.Forms.AnchorStyles.Right;
            txtUsername.Location = new System.Drawing.Point(125, 25);
            txtUsername.Name = "txtUsername";
            txtUsername.Size = new System.Drawing.Size(180, 25);
            txtUsername.TabIndex = 0;

            // lblPassword
            lblPassword.AutoSize = true;
            lblPassword.Location = new System.Drawing.Point(25, 60);
            lblPassword.Name = "lblPassword";
            lblPassword.Size = new System.Drawing.Size(90, 25);
            lblPassword.Text = "Password:";

            // txtPassword
            txtPassword.Anchor = System.Windows.Forms.AnchorStyles.Top
                | System.Windows.Forms.AnchorStyles.Left
                | System.Windows.Forms.AnchorStyles.Right;
            txtPassword.Location = new System.Drawing.Point(125, 55);
            txtPassword.Name = "txtPassword";
            txtPassword.Size = new System.Drawing.Size(180, 25);
            txtPassword.TabIndex = 1;

            // lblTns
            lblTns.AutoSize = true;
            lblTns.Location = new System.Drawing.Point(25, 90);
            lblTns.Name = "lblTns";
            lblTns.Size = new System.Drawing.Size(90, 25);
            lblTns.Text = "Host:";

            // txtAddress
            txtAddress.Anchor = System.Windows.Forms.AnchorStyles.Top
                | System.Windows.Forms.AnchorStyles.Left
                | System.Windows.Forms.AnchorStyles.Right;
            txtAddress.Location = new System.Drawing.Point(125, 85);
            txtAddress.Name = "txtAddress";
            txtAddress.Size = new System.Drawing.Size(180, 25);
            txtAddress.TabIndex = 2;
            txtAddress.Text = "localhost";

            lblPort.AutoSize = true;
            lblPort.Location = new System.Drawing.Point(25, 120);
            lblPort.Name = "lblPort";
            lblPort.Size = new System.Drawing.Size(32, 15);
            lblPort.Text = "Port:";

            // txtPort
            txtPort.Anchor = System.Windows.Forms.AnchorStyles.Top
                | System.Windows.Forms.AnchorStyles.Left
                | System.Windows.Forms.AnchorStyles.Right;
            txtPort.Location = new System.Drawing.Point(125, 115);
            txtPort.Name = "txtPort";
            txtPort.Size = new System.Drawing.Size(180, 25);
            txtPort.TabIndex = 3;
            txtPort.Text = "1521";

            lblService.AutoSize = true;
            lblService.Location = new System.Drawing.Point(25, 150);
            lblService.Name = "lblService";
            lblService.Size = new System.Drawing.Size(47, 15);
            lblService.Text = "Service:";

            // txtService
            txtService.Anchor = System.Windows.Forms.AnchorStyles.Top
                | System.Windows.Forms.AnchorStyles.Left
                | System.Windows.Forms.AnchorStyles.Right;
            txtService.Location = new System.Drawing.Point(125, 145);
            txtService.Name = "txtService";
            txtService.Size = new System.Drawing.Size(180, 25);
            txtService.TabIndex = 4;
            txtService.Text = "ORCL";

            chkRequireTcps.AutoSize = true;
            chkRequireTcps.Anchor = System.Windows.Forms.AnchorStyles.Top
                | System.Windows.Forms.AnchorStyles.Left
                | System.Windows.Forms.AnchorStyles.Right;
            chkRequireTcps.Checked = true;
            chkRequireTcps.CheckState = System.Windows.Forms.CheckState.Checked;
            chkRequireTcps.Location = new System.Drawing.Point(25, 175);
            chkRequireTcps.Name = "chkRequireTcps";
            chkRequireTcps.Size = new System.Drawing.Size(291, 19);
            chkRequireTcps.TabIndex = 5;
            chkRequireTcps.Text = "Require encrypted TCPS and server verification";
            chkRequireTcps.UseVisualStyleBackColor = true;

            // btnLogin
            btnLogin.Anchor = System.Windows.Forms.AnchorStyles.Bottom
                | System.Windows.Forms.AnchorStyles.Right;
            btnLogin.Location = new System.Drawing.Point(125, 205);
            btnLogin.Name = "btnLogin";
            btnLogin.Size = new System.Drawing.Size(180, 25);
            btnLogin.TabIndex = 6;
            btnLogin.Text = "Login";
            btnLogin.UseVisualStyleBackColor = true;
            btnLogin.Click += new System.EventHandler(btnLogin_Click);

            // btnCancel
            btnCancel.Anchor = System.Windows.Forms.AnchorStyles.Bottom
                | System.Windows.Forms.AnchorStyles.Right;
            btnCancel.DialogResult = System.Windows.Forms.DialogResult.Cancel;
            btnCancel.Location = new System.Drawing.Point(125, 235);
            btnCancel.Name = "btnCancel";
            btnCancel.Size = new System.Drawing.Size(180, 25);
            btnCancel.TabIndex = 7;
            btnCancel.Text = "Cancel";
            btnCancel.UseVisualStyleBackColor = true;
            btnCancel.Click += new System.EventHandler(btnCancel_Click);

            btnTheme.Anchor = System.Windows.Forms.AnchorStyles.Bottom
                | System.Windows.Forms.AnchorStyles.Left;
            btnTheme.Location = new System.Drawing.Point(25, 205);
            btnTheme.Name = "btnTheme";
            btnTheme.Size = new System.Drawing.Size(90, 25);
            btnTheme.TabIndex = 8;
            btnTheme.Text = "Theme...";
            btnTheme.UseVisualStyleBackColor = true;

            // LoginForm
            AcceptButton = btnLogin;
            CancelButton = btnCancel;
            AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            ClientSize = new System.Drawing.Size(350, 280);
            FormBorderStyle = System.Windows.Forms.FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = false;
            MinimumSize = new System.Drawing.Size(380, 330);
            StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            Text = "Oracle Login";

            Controls.Add(lblUsername);
            Controls.Add(txtUsername);
            Controls.Add(lblPassword);
            Controls.Add(txtPassword);
            Controls.Add(lblTns);
            Controls.Add(txtAddress);
            Controls.Add(lblPort);
            Controls.Add(txtPort);
            Controls.Add(lblService);
            Controls.Add(txtService);
            Controls.Add(chkRequireTcps);
            Controls.Add(btnTheme);
            Controls.Add(btnLogin);
            Controls.Add(btnCancel);

            ResumeLayout(false);
            PerformLayout();
        }
    }
}
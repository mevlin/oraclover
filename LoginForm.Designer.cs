namespace Oraclover
{
    partial class LoginForm
    {
        private System.ComponentModel.IContainer components = null;
        private System.Windows.Forms.Label lblUsername;
        private System.Windows.Forms.Label lblPassword;
        private System.Windows.Forms.Label lblTns;
        private System.Windows.Forms.TextBox txtUsername;
        private System.Windows.Forms.TextBox txtPassword;
        private System.Windows.Forms.TextBox txtAddress;
        private System.Windows.Forms.TextBox txtPort;
        private System.Windows.Forms.TextBox txtService;
        private System.Windows.Forms.Button btnLogin;
        private System.Windows.Forms.Button btnCancel;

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
            txtUsername = new System.Windows.Forms.TextBox();
            txtPassword = new System.Windows.Forms.TextBox();
            txtAddress = new System.Windows.Forms.TextBox();
            txtPort = new System.Windows.Forms.TextBox();
            txtService = new System.Windows.Forms.TextBox();
            btnLogin = new System.Windows.Forms.Button();
            btnCancel = new System.Windows.Forms.Button();
            SuspendLayout();

            // lblUsername
            lblUsername.AutoSize = true;
            lblUsername.Location = new System.Drawing.Point(25,  30);
            lblUsername.Name = "lblUsername";
            lblUsername.Size = new System.Drawing.Size(90, 25);
            lblUsername.Text = "Username:";

            // txtUsername
            txtUsername.Location = new System.Drawing.Point(125, 25);
            txtUsername.Name = "txtUsername";
            txtUsername.Size = new System.Drawing.Size(120, 25);

            // lblPassword
            lblPassword.AutoSize = true;
            lblPassword.Location = new System.Drawing.Point(25, 60);
            lblPassword.Name = "lblPassword";
            lblPassword.Size = new System.Drawing.Size(90, 25);
            lblPassword.Text = "Password:";

            // txtPassword
            txtPassword.Location = new System.Drawing.Point(125, 55);
            txtPassword.Name = "txtPassword";
            txtPassword.Size = new System.Drawing.Size(120, 25);

            // lblTns
            lblTns.AutoSize = true;
            lblTns.Location = new System.Drawing.Point(25, 90);
            lblTns.Name = "lblTns";
            lblTns.Size = new System.Drawing.Size(90, 25);
            lblTns.Text = "Connection:";

            // txtAddress
            txtAddress.Location = new System.Drawing.Point(125, 85);
            txtAddress.Name = "txtAddress";
            txtAddress.Size = new System.Drawing.Size(120, 25);
            txtAddress.Text = "localhost";

            // txtPort
            txtPort.Location = new System.Drawing.Point(125, 115);
            txtPort.Name = "txtPort";
            txtPort.Size = new System.Drawing.Size(120, 25);
            txtPort.Text = "1521";

            // txtService
            txtService.Location = new System.Drawing.Point(125, 145);
            txtService.Name = "txtService";
            txtService.Size = new System.Drawing.Size(120, 25);
            txtService.Text = "ORCL";

            // btnLogin
            btnLogin.Location = new System.Drawing.Point(125, 175);
            btnLogin.Name = "btnLogin";
            btnLogin.Size = new System.Drawing.Size(120, 25);
            btnLogin.Text = "Login";
            btnLogin.UseVisualStyleBackColor = true;
            btnLogin.Click += new System.EventHandler(btnLogin_Click);

            // btnCancel
            btnCancel.DialogResult = System.Windows.Forms.DialogResult.Cancel;
            btnCancel.Location = new System.Drawing.Point(125, 205);
            btnCancel.Name = "btnCancel";
            btnCancel.Size = new System.Drawing.Size(120, 25);
            btnCancel.Text = "Cancel";
            btnCancel.UseVisualStyleBackColor = true;
            btnCancel.Click += new System.EventHandler(btnCancel_Click);

            // LoginForm
            AcceptButton = btnLogin;
            CancelButton = btnCancel;
            AutoScaleDimensions = new System.Drawing.SizeF(7F, 15F);
            AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            ClientSize = new System.Drawing.Size(270, 270);
            FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            Text = "Oracle Login";

            Controls.Add(lblUsername);
            Controls.Add(txtUsername);
            Controls.Add(lblPassword);
            Controls.Add(txtPassword);
            Controls.Add(lblTns);
            Controls.Add(txtAddress);
            Controls.Add(txtPort);
            Controls.Add(txtService);
            Controls.Add(btnLogin);
            Controls.Add(btnCancel);

            ResumeLayout(false);
            PerformLayout();
        }
    }
}
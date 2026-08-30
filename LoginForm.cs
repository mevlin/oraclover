using System;
using System.Windows.Forms;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover
{
    public partial class LoginForm : Form
    {
        public string ConnectionString { get; private set; } = "";

        public LoginForm()
        {
            InitializeComponent();

            txtPassword.UseSystemPasswordChar = true;
            AcceptButton = btnLogin;
            CancelButton = btnCancel;
        }

        private void btnLogin_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(txtUsername.Text) ||
                string.IsNullOrWhiteSpace(txtPassword.Text) ||
                string.IsNullOrWhiteSpace(txtAddress.Text) ||
                string.IsNullOrWhiteSpace(txtPort.Text) ||
                string.IsNullOrWhiteSpace(txtService.Text)
                )
            {
                MessageBox.Show(
                    "Enter username, password, and TNS.",
                    "Missing Information",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);

                return;
            }

            string address = txtAddress.Text.Trim();
            string port = txtPort.Text.Trim();
            string service = txtService.Text.Trim();

            ConnectionString = new OracleConnectionStringBuilder
            {
                UserID = txtUsername.Text.Trim(),
                Password = txtPassword.Text,
                DataSource = $"{address}:{port}/{service}"
            }.ConnectionString;

            DialogResult = DialogResult.OK;
            Close();
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }
    }
}
using System;
using System.Globalization;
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
            ThemeManager.Apply(this, ThemeManager.CurrentProfile);
            btnTheme.Click += (_, _) =>
            {
                using ThemeEditorForm editor = new ThemeEditorForm(ThemeManager.CurrentProfile);
                editor.ShowDialog(this);
                ThemeManager.Apply(this, ThemeManager.CurrentProfile);
            };
        }

        private void btnLogin_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(txtUsername.Text) ||
                string.IsNullOrWhiteSpace(txtPassword.Text) ||
                string.IsNullOrWhiteSpace(txtAddress.Text) ||
                string.IsNullOrWhiteSpace(txtPort.Text) ||
                string.IsNullOrWhiteSpace(txtService.Text))
            {
                MessageBox.Show(
                    "Enter a username, password, host, port, and service name.",
                    "Missing information",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            string address = txtAddress.Text.Trim();
            string portText = txtPort.Text.Trim();
            string service = txtService.Text.Trim();

            UriHostNameType hostType = Uri.CheckHostName(address);
            if (address.Length > 253 ||
                hostType is not UriHostNameType.Dns and
                not UriHostNameType.IPv4 and
                not UriHostNameType.IPv6)
            {
                MessageBox.Show("Enter a valid host name or IP address.", "Invalid host",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture,
                out int port) || port is < 1 or > 65535)
            {
                MessageBox.Show("Enter a port between 1 and 65535.", "Invalid port",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!IsValidServiceName(service))
            {
                MessageBox.Show(
                    "The service name may contain only letters, numbers, '.', '_', '$', '#', and '-'.",
                    "Invalid service name", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!chkRequireTcps.Checked &&
                MessageBox.Show(
                    "TCPS is disabled. Credentials and database traffic may be sent unencrypted. Continue?",
                    "Unencrypted connection",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }

            string dataSource = chkRequireTcps.Checked
                ? $"(DESCRIPTION=(ADDRESS=(PROTOCOL=TCPS)(HOST={address})(PORT={port}))" +
                    $"(SECURITY=(SSL_SERVER_DN_MATCH=YES))(CONNECT_DATA=(SERVICE_NAME={service})))"
                : $"{address}:{port}/{service}";
            ConnectionString = new OracleConnectionStringBuilder
            {
                UserID = txtUsername.Text.Trim(),
                Password = txtPassword.Text,
                DataSource = dataSource
            }.ConnectionString;

            DialogResult = DialogResult.OK;
            Close();
        }

        private static bool IsValidServiceName(string service)
        {
            if (service.Length == 0 || service.Length > 128) return false;

            foreach (char character in service)
            {
                bool isAsciiLetterOrDigit =
                    character is >= 'A' and <= 'Z' or
                        >= 'a' and <= 'z' or
                        >= '0' and <= '9';
                if (!isAsciiLetterOrDigit && "_$#.-".IndexOf(character) < 0)
                {
                    return false;
                }
            }

            return true;
        }

        private void btnCancel_Click(object sender, EventArgs e)
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }
    }
}
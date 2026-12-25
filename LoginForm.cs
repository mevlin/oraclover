using System;
using System.Drawing;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows.Forms;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover
{
    public partial class LoginForm : Form
    {
        private readonly ComboBox savedConnections = new ComboBox();
        private readonly Button saveConnection = new Button();
        private readonly Button deleteConnection = new Button();
        public string ConnectionString { get; private set; } = "";
        public bool UsesTcps { get; private set; }
        public string ConnectionIdentity { get; private set; } = "";

        public LoginForm()
        {
            InitializeComponent();

            InitializeSavedConnections();
            txtPassword.UseSystemPasswordChar = true;
            AcceptButton = btnLogin;
            CancelButton = btnCancel;
            btnTheme.Visible = ThemeManager.ThemeEditorEnabled;
            ThemeManager.Apply(this, ThemeManager.CurrentProfile);
            btnTheme.Click += (_, _) =>
            {
                using ThemeEditorForm editor = new ThemeEditorForm(ThemeManager.CurrentProfile);
                editor.ShowDialog(this);
                ThemeManager.Apply(this, ThemeManager.CurrentProfile);
            };
        }

        private void InitializeSavedConnections()
        {
            ClientSize = new Size(ClientSize.Width, ClientSize.Height + 42);
            MinimumSize = new Size(MinimumSize.Width, MinimumSize.Height + 42);
            foreach (Control control in Controls)
            {
                if ((control.Anchor & AnchorStyles.Bottom) == 0)
                {
                    control.Top += 42;
                }
            }

            Label label = new Label
            {
                AutoSize = true,
                Location = new Point(25, 12),
                Text = "Saved:"
            };
            savedConnections.DropDownStyle = ComboBoxStyle.DropDownList;
            savedConnections.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            savedConnections.Location = new Point(80, 8);
            savedConnections.Size = new Size(110, 23);
            saveConnection.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            saveConnection.Location = new Point(195, 7);
            saveConnection.Size = new Size(55, 25);
            saveConnection.Text = "Save";
            deleteConnection.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            deleteConnection.Location = new Point(255, 7);
            deleteConnection.Size = new Size(70, 25);
            deleteConnection.Text = "Delete";
            Controls.Add(label);
            Controls.Add(savedConnections);
            Controls.Add(saveConnection);
            Controls.Add(deleteConnection);

            savedConnections.SelectedIndexChanged += (_, _) =>
            {
                if (savedConnections.SelectedItem is not ConnectionProfile profile) return;
                txtUsername.Text = profile.Username;
                txtAddress.Text = profile.Host;
                txtPort.Text = profile.Port.ToString(CultureInfo.InvariantCulture);
                txtService.Text = profile.Service;
                chkRequireTcps.Checked = profile.UseTcps;
                txtPassword.Clear();
            };
            saveConnection.Click += (_, _) => SaveConnectionProfile();
            deleteConnection.Click += (_, _) => DeleteConnectionProfile();
            ReloadConnectionProfiles();
        }

        private void ReloadConnectionProfiles(ConnectionProfile? select = null)
        {
            try
            {
                var profiles = LocalDataStore.LoadProfiles();
                savedConnections.Items.Clear();
                savedConnections.Items.AddRange(profiles.ToArray());
                if (select != null)
                {
                    savedConnections.SelectedItem = profiles.Find(p => p == select);
                }
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException
                or System.Text.Json.JsonException or NotSupportedException)
            {
                ReportProfileError(ex);
            }
        }

        private void SaveConnectionProfile()
        {
            string username = txtUsername.Text.Trim();
            string host = txtAddress.Text.Trim();
            string service = txtService.Text.Trim();
            if (username.Length == 0 || host.Length > 253 ||
                Uri.CheckHostName(host) == UriHostNameType.Unknown ||
                !int.TryParse(txtPort.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture,
                    out int port) || port is < 1 or > 65535 ||
                !IsValidServiceName(service))
            {
                MessageBox.Show(this, "Enter a valid username, host, port, and service before saving.",
                    "Save connection", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            ConnectionProfile profile = new ConnectionProfile(
                username, host, port, service, chkRequireTcps.Checked);
            try
            {
                LocalDataStore.SaveProfile(profile);
                string password = txtPassword.Text;
                ReloadConnectionProfiles(profile);
                txtPassword.Text = password;
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException
                or System.Text.Json.JsonException or NotSupportedException)
            {
                ReportProfileError(ex);
            }
        }

        private void DeleteConnectionProfile()
        {
            if (savedConnections.SelectedItem is not ConnectionProfile profile) return;
            if (MessageBox.Show(this, $"Delete saved connection '{profile}'?", "Delete connection",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try
            {
                LocalDataStore.DeleteProfile(profile);
                ReloadConnectionProfiles();
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException
                or System.Text.Json.JsonException or NotSupportedException)
            {
                ReportProfileError(ex);
            }
        }

        private void ReportProfileError(Exception ex)
        {
            AppErrorLog.Write(ex, "Accessing saved connections");
            MessageBox.Show(this, $"Unable to access saved connections next to the executable: {ex.Message}",
                "Saved connections", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private async void btnLogin_Click(object sender, EventArgs e)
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

            bool useTcps = chkRequireTcps.Checked;
            if (!useTcps &&
                MessageBox.Show(
                    "TCPS is disabled. Credentials and database traffic may be sent unencrypted. Continue?",
                    "Unencrypted connection",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }

            string username = txtUsername.Text.Trim();
            string password = txtPassword.Text;
            string connectionString = BuildConnectionString(
                username, password, address, port, service, useTcps);

            SetConnecting(true);
            UseWaitCursor = true;
            try
            {
                Exception? connectionError = await TestConnectionAsync(connectionString);
                if (connectionError != null)
                {
                    AppErrorLog.Write(
                        connectionError,
                        $"Testing {(useTcps ? "TCPS" : "TCP")} login connection");
                    string message = useTcps
                        ? "Unable to connect using TCPS."
                        : "Unable to connect using TCP.";
                    if (useTcps)
                    {
                        message += Environment.NewLine +
                            "If this listener intentionally uses unencrypted TCP, uncheck the " +
                            "TCPS option and try again.";
                    }

                    MessageBox.Show(
                        $"{message}{Environment.NewLine}{Environment.NewLine}{connectionError.Message}",
                        "Login failed",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return;
                }

                ConnectionString = connectionString;
                UsesTcps = useTcps;
                ConnectionIdentity = $"{username} @ {address}:{port}/{service}";
                DialogResult = DialogResult.OK;
                Close();
            }
            finally
            {
                if (!IsDisposed)
                {
                    SetConnecting(false);
                    UseWaitCursor = false;
                }
            }
        }

        private void SetConnecting(bool connecting)
        {
            btnLogin.Enabled = !connecting;
            btnLogin.Text = connecting ? "Connecting..." : "Login";
            btnCancel.Enabled = !connecting;
            btnTheme.Enabled = !connecting;
            txtUsername.Enabled = !connecting;
            txtPassword.Enabled = !connecting;
            txtAddress.Enabled = !connecting;
            txtPort.Enabled = !connecting;
            txtService.Enabled = !connecting;
            chkRequireTcps.Enabled = !connecting;
            savedConnections.Enabled = !connecting;
            saveConnection.Enabled = !connecting;
            deleteConnection.Enabled = !connecting;
        }

        private static string BuildConnectionString(
            string username,
            string password,
            string address,
            int port,
            string service,
            bool useTcps)
        {
            string dataSource = useTcps
                ? $"(DESCRIPTION=(ADDRESS=(PROTOCOL=TCPS)(HOST={address})(PORT={port}))" +
                    $"(SECURITY=(SSL_SERVER_DN_MATCH=YES))(CONNECT_DATA=(SERVICE_NAME={service})))"
                : $"{address}:{port}/{service}";
            return new OracleConnectionStringBuilder
            {
                UserID = username,
                Password = password,
                DataSource = dataSource
            }.ConnectionString;
        }

        private static Task<Exception?> TestConnectionAsync(string connectionString)
        {
            return Task.Run<Exception?>(() =>
            {
                try
                {
                    using OracleConnection connection = new OracleConnection(connectionString);
                    connection.Open();
                    return null;
                }
                catch (Exception ex)
                {
                    return ex;
                }
            });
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
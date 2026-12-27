using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Oraclover
{
    public sealed class MainForm : Form
    {
        private readonly List<DatabaseBrowserForm> browserWindows =
            new List<DatabaseBrowserForm>();
        private readonly Label connectionStatus;
        private readonly Button openBrowserButton;
        private readonly Button connectButton;
        private readonly Button disconnectButton;
        private readonly Button themeButton;
        private readonly System.Threading.Timer memoryCleanupTimer;
        private string? connectionString;
        private bool usesTcps;
        private string? connectionIdentity;
        private bool isDemoMode;
        private bool closeConfirmed;

        public MainForm()
        {
            Text = "Oraclover - Main Window";
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = true;
            ClientSize = new Size(560, 280);
            MinimumSize = new Size(576, 319);

            Font headingFont = new Font(Font, FontStyle.Bold);
            Label heading = new Label
            {
                AutoSize = true,
                Font = headingFont,
                Location = new Point(24, 22),
                Text = "Oraclover Main Window"
            };
            Label description = new Label
            {
                AutoSize = false,
                Location = new Point(24, 52),
                Size = new Size(512, 38),
                Text = "Keep this window open to manage your database connection " +
                    "and browser windows."
            };
            connectionStatus = new Label
            {
                AutoSize = false,
                Location = new Point(24, 99),
                Size = new Size(512, 32),
                TextAlign = ContentAlignment.MiddleLeft
            };

            openBrowserButton = new Button
            {
                Location = new Point(24, 145),
                Size = new Size(245, 42),
                Text = "Open browser window",
                UseVisualStyleBackColor = true
            };
            disconnectButton = new Button
            {
                Location = new Point(291, 145),
                Size = new Size(245, 42),
                Text = "Disconnect and log in...",
                UseVisualStyleBackColor = true
            };
            connectButton = new Button
            {
                Location = new Point(24, 199),
                Size = new Size(245, 36),
                Text = "Connect to database...",
                UseVisualStyleBackColor = true
            };
            themeButton = new Button
            {
                Location = new Point(291, 18),
                Size = new Size(245, 32),
                Text = "Appearance...",
                UseVisualStyleBackColor = true
            };
            Button exitButton = new Button
            {
                Location = new Point(291, 199),
                Size = new Size(245, 36),
                Text = "Close Oraclover",
                UseVisualStyleBackColor = true
            };

            openBrowserButton.Click += (_, _) => OpenBrowserWindow();
            disconnectButton.Click += (_, _) => DisconnectAndLogin();
            connectButton.Click += (_, _) => ShowLoginWindow();
            themeButton.Click += (_, _) =>
            {
                using ThemeEditorForm editor = new ThemeEditorForm(ThemeManager.CurrentProfile);
                editor.ShowDialog(this);
            };
            exitButton.Click += (_, _) => Close();
            Shown += (_, _) => ShowLoginWindow();
            Activated += (_, _) => BringToFront();
            FormClosing += MainForm_FormClosing;

            Controls.Add(heading);
            Controls.Add(description);
            Controls.Add(connectionStatus);
            Controls.Add(openBrowserButton);
            Controls.Add(disconnectButton);
            Controls.Add(connectButton);
            Controls.Add(themeButton);
            Controls.Add(exitButton);

            Icon? applicationIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (applicationIcon != null) Icon = applicationIcon;

            ThemeManager.Apply(this, ThemeManager.CurrentProfile);
            ThemeManager.ProfileChanged += ApplyThemeProfile;
            UpdateConnectionStatus();
            memoryCleanupTimer = new System.Threading.Timer(
                static _ => GC.Collect(
                    GC.MaxGeneration, GCCollectionMode.Forced, blocking: false, compacting: false),
                null,
                TimeSpan.FromSeconds(5),
                TimeSpan.FromSeconds(5));
            Disposed += (_, _) =>
            {
                memoryCleanupTimer.Dispose();
                headingFont.Dispose();
                ThemeManager.ProfileChanged -= ApplyThemeProfile;
            };
        }

        private void ApplyThemeProfile()
        {
            ThemeManager.Apply(this, ThemeManager.CurrentProfile);
            UpdateConnectionStatus();
        }

        private void ShowLoginWindow()
        {
            if (connectionString != null || isDemoMode) return;

            using LoginForm loginForm = new LoginForm();
            if (loginForm.ShowDialog(this) != DialogResult.OK) return;

            isDemoMode = loginForm.IsDemoMode;
            connectionString = isDemoMode ? null : loginForm.ConnectionString;
            usesTcps = loginForm.UsesTcps;
            connectionIdentity = isDemoMode ? "OFFLINE DEMO - fictional data" : loginForm.ConnectionIdentity;
            UpdateConnectionStatus();
            OpenBrowserWindow();
        }

        private void OpenBrowserWindow()
        {
            if ((!isDemoMode && connectionString == null) ||
                connectionIdentity == null ||
                IsDisposed ||
                Disposing)
            {
                return;
            }

            DatabaseBrowserForm browser = isDemoMode
                ? DatabaseBrowserForm.CreateDemo(OpenBrowserWindow, DisconnectAndLogin)
                : new DatabaseBrowserForm(
                    connectionString!, usesTcps, connectionIdentity,
                    OpenBrowserWindow, DisconnectAndLogin);
            browser.StartPosition = FormStartPosition.CenterScreen;
            browserWindows.Add(browser);
            browser.FormClosed += (_, _) => browserWindows.Remove(browser);
            browser.Activated += (_, _) => browser.BringToFront();
            browser.Show();
        }

        private void DisconnectAndLogin()
        {
            if (connectionString == null && !isDemoMode) return;
            if (!CloseBrowserWindows()) return;

            connectionString = null;
            isDemoMode = false;
            connectionIdentity = null;
            UpdateConnectionStatus();
            ShowLoginWindow();
        }

        private bool CloseBrowserWindows()
        {
            foreach (DatabaseBrowserForm browser in browserWindows.ToArray())
            {
                browser.Close();
                if (!browser.IsDisposed)
                {
                    return false;
                }
            }

            return true;
        }

        private void UpdateConnectionStatus()
        {
            bool isConnected = connectionString != null || isDemoMode;
            connectionStatus.Text = isDemoMode
                ? "Offline demo - fictional data (no database connection)."
                : isConnected
                ? $"Connected: {connectionIdentity}"
                : "Not connected to a database.";
            openBrowserButton.Enabled = isConnected;
            disconnectButton.Enabled = isConnected;
            connectButton.Enabled = !isConnected;
        }

        private void MainForm_FormClosing(object? sender, FormClosingEventArgs e)
        {
            if (closeConfirmed) return;

            if (MessageBox.Show(
                this,
                "Closing the main Oraclover window will close the application. Continue?",
                "Close Oraclover",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                e.Cancel = true;
                return;
            }

            if (!CloseBrowserWindows())
            {
                e.Cancel = true;
                return;
            }

            closeConfirmed = true;
        }
    }
}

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
            ClientSize = new Size(560, 304);
            MinimumSize = new Size(576, 343);

            Font headingFont = new Font(Font, FontStyle.Bold);
            Label heading = new Label
            {
                AutoSize = true,
                Font = headingFont,
                Location = new Point(24, 46),
                Text = "Oraclover Main Window"
            };
            Label description = new Label
            {
                AutoSize = false,
                Location = new Point(24, 76),
                Size = new Size(512, 38),
                Text = "Keep this window open to manage your database connection " +
                    "and browser windows."
            };
            connectionStatus = new Label
            {
                AutoSize = false,
                Location = new Point(24, 123),
                Size = new Size(512, 32),
                TextAlign = ContentAlignment.MiddleLeft
            };

            openBrowserButton = new Button
            {
                Location = new Point(24, 169),
                Size = new Size(245, 42),
                Text = "Open browser window",
                UseVisualStyleBackColor = true
            };
            disconnectButton = new Button
            {
                Location = new Point(291, 169),
                Size = new Size(245, 42),
                Text = "Disconnect and log in...",
                UseVisualStyleBackColor = true
            };
            connectButton = new Button
            {
                Location = new Point(24, 223),
                Size = new Size(245, 36),
                Text = "Connect to database...",
                UseVisualStyleBackColor = true
            };
            themeButton = new Button
            {
                Location = new Point(291, 42),
                Size = new Size(245, 32),
                Text = "Appearance...",
                UseVisualStyleBackColor = true
            };
            Button exitButton = new Button
            {
                Location = new Point(291, 223),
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
            FormClosing += MainForm_FormClosing;

            MenuStrip menu = new MenuStrip();
            ToolStripMenuItem windowMenu = new ToolStripMenuItem("Window");
            windowMenu.DropDownItems.Add(new ToolStripMenuItem("No open windows") { Enabled = false });
            windowMenu.DropDownOpening += (_, _) =>
            {
                windowMenu.DropDownItems.Clear();
                int number = 0;
                foreach (Form window in Application.OpenForms)
                {
                    if (window == this || !window.Visible || window.IsDisposed) continue;
                    number++;
                    ToolStripMenuItem item = new ToolStripMenuItem($"{number}. {window.Text.Replace("&", "&&")}")
                    {
                        Enabled = window.Enabled,
                        BackColor = windowMenu.DropDown.BackColor,
                        ForeColor = windowMenu.DropDown.ForeColor
                    };
                    item.Click += (_, _) =>
                    {
                        if (window.WindowState == FormWindowState.Minimized)
                            window.WindowState = FormWindowState.Normal;
                        window.Activate();
                    };
                    windowMenu.DropDownItems.Add(item);
                }
                if (windowMenu.DropDownItems.Count == 0)
                    windowMenu.DropDownItems.Add(new ToolStripMenuItem("No open windows") { Enabled = false });
            };
            menu.Items.Add(windowMenu);
            MainMenuStrip = menu;
            Controls.Add(heading);
            Controls.Add(description);
            Controls.Add(connectionStatus);
            Controls.Add(openBrowserButton);
            Controls.Add(disconnectButton);
            Controls.Add(connectButton);
            Controls.Add(themeButton);
            Controls.Add(exitButton);
            Controls.Add(menu);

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
            browser.Show();
            browser.Activate();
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
            Text = isConnected && connectionIdentity != null
                ? $"Oraclover - Main Window - {connectionIdentity}"
                : "Oraclover - Main Window";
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

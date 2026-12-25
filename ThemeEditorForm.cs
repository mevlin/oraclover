using System;
using System.Drawing;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Oraclover
{
    internal sealed class ThemeEditorForm : Form
    {
        private readonly ThemeProfile profile;
        private readonly ComboBox themeFiles = new ComboBox();
        private readonly ComboBox fontFamily = new ComboBox();
        private readonly NumericUpDown fontSize = new NumericUpDown();
        private readonly Panel previewPanel = new Panel();
        private readonly GroupBox previewGroup = new GroupBox();
        private readonly DataGridView previewGrid = new DataGridView();
        private readonly Button[] colorButtons = new Button[6];
        private readonly string[] colorNames =
        {
            "Background",
            "Surface",
            "Text",
            "Accent / selection",
            "Borders / grid",
            "Alternate rows"
        };

        public ThemeEditorForm(ThemeProfile currentProfile)
        {
            profile = currentProfile.Copy();
            Text = "Theme Editor";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(940, 620);
            MinimumSize = new Size(820, 560);
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = false;
            MaximizeBox = true;

            TableLayoutPanel layout = new TableLayoutPanel
            {
                ColumnCount = 2,
                Dock = DockStyle.Fill,
                Padding = new Padding(12),
                RowCount = 2
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 350F));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));

            GroupBox settingsGroup = new GroupBox
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(10),
                Text = "Theme settings"
            };
            TableLayoutPanel settings = new TableLayoutPanel
            {
                ColumnCount = 2,
                Dock = DockStyle.Fill,
                RowCount = 9
            };
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54F));
            settings.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46F));
            settings.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            settings.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            settings.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            for (int i = 0; i < colorNames.Length; i++)
            {
                settings.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            }

            Label themeFilesLabel = new Label
            {
                Dock = DockStyle.Fill,
                Text = "Theme",
                TextAlign = ContentAlignment.MiddleLeft
            };
            themeFiles.Dock = DockStyle.Fill;
            themeFiles.DropDownStyle = ComboBoxStyle.DropDownList;
            themeFiles.AccessibleName = "Theme";
            themeFiles.DropDownWidth = 300;
            themeFiles.MaxDropDownItems = 12;
            settings.Controls.Add(themeFilesLabel, 0, 0);
            settings.Controls.Add(themeFiles, 1, 0);

            Label fontLabel = new Label
            {
                Dock = DockStyle.Fill,
                Text = "Font family",
                TextAlign = ContentAlignment.MiddleLeft
            };
            fontFamily.Dock = DockStyle.Fill;
            fontFamily.DropDownStyle = ComboBoxStyle.DropDownList;
            using (InstalledFontCollection installedFonts = new InstalledFontCollection())
            {
                fontFamily.Items.AddRange(installedFonts.Families
                    .Select(font => font.Name)
                    .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
                    .Cast<object>()
                    .ToArray());
            }

            Label sizeLabel = new Label
            {
                Dock = DockStyle.Fill,
                Text = "Font size (pt)",
                TextAlign = ContentAlignment.MiddleLeft
            };
            fontSize.DecimalPlaces = 1;
            fontSize.Dock = DockStyle.Left;
            fontSize.Increment = 0.5M;
            fontSize.Maximum = 24;
            fontSize.Minimum = 8;
            fontSize.Width = 100;

            settings.Controls.Add(fontLabel, 0, 1);
            settings.Controls.Add(fontFamily, 1, 1);
            settings.Controls.Add(sizeLabel, 0, 2);
            settings.Controls.Add(fontSize, 1, 2);

            for (int i = 0; i < colorNames.Length; i++)
            {
                Label label = new Label
                {
                    Dock = DockStyle.Fill,
                    Text = colorNames[i],
                    TextAlign = ContentAlignment.MiddleLeft
                };
                Button colorButton = new Button
                {
                    Dock = DockStyle.Fill,
                    Text = "Choose color...",
                    Tag = i
                };
                colorButton.Click += ColorButton_Click;
                colorButtons[i] = colorButton;
                settings.Controls.Add(label, 0, i + 3);
                settings.Controls.Add(colorButton, 1, i + 3);
            }

            settingsGroup.Controls.Add(settings);

            previewGroup.Dock = DockStyle.Fill;
            previewGroup.Padding = new Padding(12);
            previewGroup.Text = "Live preview";
            previewPanel.Dock = DockStyle.Fill;
            TableLayoutPanel previewLayout = new TableLayoutPanel
            {
                ColumnCount = 1,
                Dock = DockStyle.Fill,
                Padding = new Padding(8),
                RowCount = 4
            };
            previewLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            previewLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            previewLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            previewLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            Label previewLabel = new Label
            {
                Dock = DockStyle.Fill,
                Text = "Sample table browser — connected",
                TextAlign = ContentAlignment.MiddleLeft
            };
            TextBox previewTextBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Text = "Search tables..."
            };
            Button previewButton = new Button
            {
                Anchor = AnchorStyles.Left,
                AutoSize = true,
                Text = "Apply filter"
            };
            previewGrid.AllowUserToAddRows = false;
            previewGrid.AllowUserToDeleteRows = false;
            previewGrid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            previewGrid.ColumnCount = 2;
            previewGrid.Columns[0].Name = "TABLE_NAME";
            previewGrid.Columns[1].Name = "STATUS";
            previewGrid.Rows.Add("CUSTOMERS", "READY");
            previewGrid.Rows.Add("ORDERS", "READY");
            previewGrid.Dock = DockStyle.Fill;
            previewGrid.ReadOnly = true;
            previewGrid.RowHeadersVisible = false;
            previewLayout.Controls.Add(previewLabel, 0, 0);
            previewLayout.Controls.Add(previewTextBox, 0, 1);
            previewLayout.Controls.Add(previewButton, 0, 2);
            previewLayout.Controls.Add(previewGrid, 0, 3);
            previewPanel.Controls.Add(previewLayout);
            previewGroup.Controls.Add(previewPanel);

            FlowLayoutPanel actions = new FlowLayoutPanel
            {
                AutoSize = false,
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false
            };
            Button cancelButton = new Button { AutoSize = true, Text = "Cancel" };
            Button applyButton = new Button { AutoSize = true, Text = "Apply theme" };
            Button saveButton = new Button { AutoSize = true, Text = "Save profile..." };
            Button importButton = new Button { AutoSize = true, Text = "Import profile..." };
            Button resetButton = new Button { AutoSize = true, Text = "Reset to default" };
            actions.Controls.Add(cancelButton);
            actions.Controls.Add(applyButton);
            actions.Controls.Add(saveButton);
            actions.Controls.Add(importButton);
            actions.Controls.Add(resetButton);

            layout.Controls.Add(settingsGroup, 0, 0);
            layout.Controls.Add(previewGroup, 1, 0);
            layout.Controls.Add(actions, 0, 1);
            layout.SetColumnSpan(actions, 2);
            Controls.Add(layout);

            CancelButton = cancelButton;
            cancelButton.Click += (_, _) => Close();
            applyButton.Click += ApplyButton_Click;
            saveButton.Click += SaveButton_Click;
            importButton.Click += ImportButton_Click;
            resetButton.Click += (_, _) => ResetToDefault();
            themeFiles.DropDown += (_, _) => RefreshThemeFiles();
            themeFiles.SelectionChangeCommitted += (_, _) =>
            {
                if (themeFiles.SelectedItem is string fileName)
                {
                    if (!LoadTheme(() => ThemeProfileStore.Load(
                        Path.Combine(ThemeProfileStore.ThemeDirectoryPath, fileName))))
                    {
                        themeFiles.SelectedIndex = -1;
                    }
                }
            };
            fontFamily.SelectedIndexChanged += (_, _) =>
            {
                if (fontFamily.SelectedItem is string name) profile.FontFamily = name;
                UpdatePreview();
            };
            fontSize.ValueChanged += (_, _) =>
            {
                profile.FontSize = (float)fontSize.Value;
                UpdatePreview();
            };

            PopulateSettings();
            UpdatePreview();
            RefreshThemeFiles();
        }

        private void PopulateSettings()
        {
            int fontIndex = -1;
            for (int i = 0; i < fontFamily.Items.Count; i++)
            {
                if (string.Equals(
                    fontFamily.Items[i]?.ToString(),
                    profile.FontFamily,
                    StringComparison.OrdinalIgnoreCase))
                {
                    fontIndex = i;
                    break;
                }
            }

            if (fontIndex >= 0)
            {
                fontFamily.SelectedIndex = fontIndex;
            }
            else if (fontFamily.Items.Count > 0)
            {
                fontFamily.SelectedItem = "Segoe UI";
                if (fontFamily.SelectedIndex < 0) fontFamily.SelectedIndex = 0;
            }

            fontSize.Value = Math.Clamp((decimal)profile.FontSize, fontSize.Minimum, fontSize.Maximum);
            UpdateColorButtons();
        }

        private bool LoadTheme(Func<ThemeProfile> load)
        {
            try
            {
                CopyProfile(load(), profile);
                PopulateSettings();
                UpdatePreview();
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                System.Text.Json.JsonException or NotSupportedException)
            {
                AppErrorLog.Write(ex, "Loading theme file");
                MessageBox.Show(this, $"Unable to load the theme file: {ex.Message}",
                    "Theme Editor", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        private void ResetToDefault()
        {
            if (LoadTheme(ThemeProfileStore.LoadLight))
            {
                themeFiles.SelectedItem = themeFiles.Items.Cast<string>().FirstOrDefault(
                    name => string.Equals(name, "Light.json", StringComparison.OrdinalIgnoreCase));
            }
        }

        private void RefreshThemeFiles()
        {
            try
            {
                string? selected = themeFiles.SelectedItem as string;
                string[] files = Directory.GetFiles(ThemeProfileStore.ThemeDirectoryPath, "*.json")
                    .Select(Path.GetFileName)
                    .Where(name => name != null)
                    .Select(name => name!)
                    .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
                    .ToArray();
                themeFiles.Items.Clear();
                themeFiles.Items.AddRange(files);
                themeFiles.SelectedItem = selected;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                NotSupportedException)
            {
                AppErrorLog.Write(ex, "Listing theme files");
                MessageBox.Show(this, $"Unable to list theme files: {ex.Message}",
                    "Theme Editor", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ColorButton_Click(object? sender, EventArgs e)
        {
            if (sender is not Button button || button.Tag is not int index) return;

            using ColorDialog dialog = new ColorDialog
            {
                FullOpen = true,
                Color = GetColor(index)
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            SetColor(index, dialog.Color);
            UpdatePreview();
        }

        private void UpdatePreview()
        {
            ThemeManager.Apply(this, profile);
            UpdateColorButtons();
        }

        private void UpdateColorButtons()
        {
            for (int i = 0; i < colorButtons.Length; i++)
            {
                Color color = GetColor(i);
                colorButtons[i].BackColor = color;
                colorButtons[i].ForeColor = color.GetBrightness() < 0.5F
                    ? Color.White
                    : Color.Black;
                colorButtons[i].Text = ColorTranslator.ToHtml(color);
            }
        }

        private Color GetColor(int index)
        {
            string value = index switch
            {
                0 => profile.Background,
                1 => profile.Surface,
                2 => profile.Foreground,
                3 => profile.Accent,
                4 => profile.Border,
                _ => profile.AlternateRow
            };
            return Color.FromArgb(
                Convert.ToInt32(value.Substring(1, 2), 16),
                Convert.ToInt32(value.Substring(3, 2), 16),
                Convert.ToInt32(value.Substring(5, 2), 16));
        }

        private void SetColor(int index, Color color)
        {
            string value = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
            switch (index)
            {
                case 0:
                    profile.Background = value;
                    break;
                case 1:
                    profile.Surface = value;
                    break;
                case 2:
                    profile.Foreground = value;
                    break;
                case 3:
                    profile.Accent = value;
                    break;
                case 4:
                    profile.Border = value;
                    break;
                default:
                    profile.AlternateRow = value;
                    break;
            }
        }

        private void ApplyButton_Click(object? sender, EventArgs e)
        {
            try
            {
                ThemeProfileStore.SaveDefault(profile);
                ThemeManager.SetProfile(profile);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex, "Applying and saving theme profile");
                MessageBox.Show(
                    $"Unable to apply and save the theme: {ex.Message}",
                    "Theme Editor",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void SaveButton_Click(object? sender, EventArgs e)
        {
            try
            {
                Directory.CreateDirectory(ThemeProfileStore.ThemeDirectoryPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                NotSupportedException)
            {
                AppErrorLog.Write(ex, "Preparing theme folder");
                MessageBox.Show(this, $"Unable to open the theme folder: {ex.Message}",
                    "Theme Editor", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            using SaveFileDialog dialog = new SaveFileDialog
            {
                AddExtension = true,
                DefaultExt = "json",
                FileName = "MyTheme.json",
                InitialDirectory = ThemeProfileStore.ThemeDirectoryPath,
                Filter = "JSON theme files (*.json)|*.json",
                OverwritePrompt = true
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                ThemeProfileStore.Save(dialog.FileName, profile);
                RefreshThemeFiles();
                MessageBox.Show(
                    "Theme profile saved.",
                    "Theme Editor",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex, "Saving theme profile");
                MessageBox.Show(
                    $"Unable to save the theme profile: {ex.Message}",
                    "Theme Editor",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void ImportButton_Click(object? sender, EventArgs e)
        {
            using OpenFileDialog dialog = new OpenFileDialog
            {
                CheckFileExists = true,
                InitialDirectory = ThemeProfileStore.ThemeDirectoryPath,
                Filter = "Oraclover theme profiles (*.oraclover-theme.json;*.json)|*.oraclover-theme.json;*.json|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            try
            {
                ThemeProfile imported = ThemeProfileStore.Load(dialog.FileName);
                CopyProfile(imported, profile);
                PopulateSettings();
                UpdatePreview();
                themeFiles.SelectedIndex = -1;
            }
            catch (Exception ex)
            {
                AppErrorLog.Write(ex, "Importing theme profile");
                MessageBox.Show(
                    $"Unable to import the theme profile: {ex.Message}",
                    "Theme Editor",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private static void CopyProfile(ThemeProfile source, ThemeProfile destination)
        {
            destination.SchemaVersion = source.SchemaVersion;
            destination.Background = source.Background;
            destination.Surface = source.Surface;
            destination.Foreground = source.Foreground;
            destination.Accent = source.Accent;
            destination.Border = source.Border;
            destination.AlternateRow = source.AlternateRow;
            destination.FontFamily = source.FontFamily;
            destination.FontSize = source.FontSize;
        }
    }
}

using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Oraclover
{
    internal static class ThemeManager
    {
        public static bool ThemeEditorEnabled { get; } = false;

        private static ThemeProfile currentProfile = ThemeProfile.CreateLight();

        public static event System.Action? ProfileChanged;

        public static ThemeProfile CurrentProfile => currentProfile;

        public static void SetProfile(ThemeProfile profile)
        {
            currentProfile = profile.Copy();
            ProfileChanged?.Invoke();
        }

        public static void Apply(Control root, ThemeProfile profile)
        {
            if (root is Form form && form.AutoScaleMode != AutoScaleMode.Font)
            {
                form.AutoScaleDimensions = new SizeF(7F, 15F);
                form.AutoScaleMode = AutoScaleMode.Font;
            }

            Font font = new Font(profile.FontFamily, profile.FontSize);
            Apply(root, profile, font);
            if (root is ContainerControl container)
            {
                container.PerformAutoScale();
                container.PerformLayout();
            }
        }

        private static void Apply(Control root, ThemeProfile profile, Font font)
        {
            Color background = ParseColor(profile.Background);
            Color surface = ParseColor(profile.Surface);
            Color foreground = ParseColor(profile.Foreground);
            Color accent = ParseColor(profile.Accent);
            Color border = ParseColor(profile.Border);
            Color alternate = ParseColor(profile.AlternateRow);

            root.BackColor = background;
            root.ForeColor = foreground;
            root.Font = font;

            if (root is DataGridView grid)
            {
                grid.BackgroundColor = background;
                grid.GridColor = border;
                grid.EnableHeadersVisualStyles = false;
                grid.DefaultCellStyle.BackColor = surface;
                grid.DefaultCellStyle.ForeColor = foreground;
                grid.DefaultCellStyle.SelectionBackColor = accent;
                grid.DefaultCellStyle.SelectionForeColor = foreground;
                grid.DefaultCellStyle.Font = font;
                grid.RowsDefaultCellStyle.BackColor = surface;
                grid.RowsDefaultCellStyle.ForeColor = foreground;
                grid.RowsDefaultCellStyle.SelectionBackColor = accent;
                grid.RowsDefaultCellStyle.SelectionForeColor = foreground;
                grid.AlternatingRowsDefaultCellStyle.BackColor = alternate;
                grid.AlternatingRowsDefaultCellStyle.ForeColor = foreground;
                grid.ColumnHeadersDefaultCellStyle.BackColor = background;
                grid.ColumnHeadersDefaultCellStyle.ForeColor = foreground;
                grid.ColumnHeadersDefaultCellStyle.Font = new Font(font, FontStyle.Bold);
                grid.RowHeadersDefaultCellStyle.BackColor = background;
                grid.RowHeadersDefaultCellStyle.ForeColor = foreground;
                grid.RowHeadersDefaultCellStyle.SelectionBackColor = accent;
            }
            else if (root is Button button)
            {
                button.UseVisualStyleBackColor = false;
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = surface;
                button.ForeColor = foreground;
                button.FlatAppearance.BorderColor = border;
                button.FlatAppearance.MouseOverBackColor = accent;
            }
            else if (root is TextBoxBase textBox)
            {
                textBox.BackColor = surface;
                textBox.ForeColor = foreground;
                ApplyNativeTheme(textBox, profile);
            }
            else if (root is ListBox listBox)
            {
                listBox.BackColor = surface;
                listBox.ForeColor = foreground;
                ApplyNativeTheme(listBox, profile);
            }
            else if (root is ComboBox comboBox)
            {
                comboBox.BackColor = surface;
                comboBox.ForeColor = foreground;
                ApplyNativeTheme(comboBox, profile);
            }
            else if (root is SplitContainer splitContainer)
            {
                splitContainer.Panel1.BackColor = background;
                splitContainer.Panel2.BackColor = background;
            }
            else if (root is TabPage)
            {
                root.BackColor = surface;
            }

            if (root is DataGridView)
            {
                ApplyNativeTheme(root, profile);
            }

            if (root is ToolStrip toolStrip)
            {
                toolStrip.BackColor = surface;
                toolStrip.ForeColor = foreground;
                toolStrip.Renderer = new ToolStripProfessionalRenderer(
                    new ThemeColorTable(profile));
                ApplyToolStripItems(toolStrip.Items, profile);
            }

            foreach (Control child in root.Controls)
            {
                Apply(child, profile, font);
            }
        }

        private static void ApplyToolStripItems(
            ToolStripItemCollection items,
            ThemeProfile profile)
        {
            Color background = ParseColor(profile.Surface);
            Color foreground = ParseColor(profile.Foreground);
            foreach (ToolStripItem item in items)
            {
                item.BackColor = background;
                item.ForeColor = foreground;
                if (item is ToolStripDropDownItem dropDownItem)
                {
                    dropDownItem.DropDown.BackColor = background;
                    dropDownItem.DropDown.ForeColor = foreground;
                    dropDownItem.DropDown.Renderer = new ToolStripProfessionalRenderer(
                        new ThemeColorTable(profile));
                    ApplyToolStripItems(dropDownItem.DropDownItems, profile);
                }
            }
        }

        private static void ApplyNativeTheme(Control control, ThemeProfile profile)
        {
            Color background = ParseColor(profile.Background);
            control.Tag = background.GetBrightness() < 0.5F;
            control.HandleCreated -= NativeThemeHandleCreated;
            control.HandleCreated += NativeThemeHandleCreated;
            if (control.IsHandleCreated)
            {
                bool darkMode = control.Tag is true;
                SetWindowTheme(control.Handle, darkMode ? "DarkMode_Explorer" : null, null);
            }
        }

        private static void NativeThemeHandleCreated(object? sender, System.EventArgs e)
        {
            if (sender is Control control && control.Tag is bool darkMode)
            {
                SetWindowTheme(control.Handle, darkMode ? "DarkMode_Explorer" : null, null);
            }
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(
            System.IntPtr windowHandle,
            string? applicationName,
            string? subIdList);

        internal static Color ParseColor(string value)
        {
            return Color.FromArgb(
                Convert.ToInt32(value.Substring(1, 2), 16),
                Convert.ToInt32(value.Substring(3, 2), 16),
                Convert.ToInt32(value.Substring(5, 2), 16));
        }

        private sealed class ThemeColorTable : ProfessionalColorTable
        {
            private readonly ThemeProfile profile;

            public ThemeColorTable(ThemeProfile profile)
            {
                this.profile = profile;
            }

            public override Color ToolStripDropDownBackground =>
                ParseColor(profile.Surface);
            public override Color MenuItemBorder =>
                ParseColor(profile.Border);
            public override Color MenuItemSelected =>
                ParseColor(profile.Accent);
            public override Color ToolStripBorder =>
                ParseColor(profile.Border);
            public override Color ToolStripGradientBegin =>
                ParseColor(profile.Surface);
            public override Color ToolStripGradientMiddle =>
                ParseColor(profile.Surface);
            public override Color ToolStripGradientEnd =>
                ParseColor(profile.Surface);
            public override Color MenuItemSelectedGradientBegin =>
                ParseColor(profile.Accent);
            public override Color MenuItemSelectedGradientEnd =>
                ParseColor(profile.Accent);
            public override Color MenuItemPressedGradientBegin =>
                ParseColor(profile.Accent);
            public override Color MenuItemPressedGradientEnd =>
                ParseColor(profile.Accent);
            public override Color ImageMarginGradientBegin =>
                ParseColor(profile.Surface);
            public override Color ImageMarginGradientMiddle =>
                ParseColor(profile.Surface);
            public override Color ImageMarginGradientEnd =>
                ParseColor(profile.Surface);
        }
    }
}

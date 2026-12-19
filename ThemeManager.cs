using System.Drawing;
using System.Windows.Forms;

namespace Oraclover
{
    internal static class ThemeManager
    {
        private static readonly Color DarkBackground = Color.FromArgb(30, 30, 30);
        private static readonly Color DarkSurface = Color.FromArgb(45, 45, 48);
        private static readonly Color DarkAlternate = Color.FromArgb(38, 38, 40);
        private static readonly Color DarkForeground = Color.FromArgb(230, 230, 230);
        private static readonly Color DarkBorder = Color.FromArgb(70, 70, 74);
        private static readonly Color DarkSelection = Color.FromArgb(55, 85, 125);

        public static void Apply(Control root, bool darkMode)
        {
            Color background = darkMode ? DarkBackground : SystemColors.Control;
            Color surface = darkMode ? DarkSurface : SystemColors.Window;
            Color foreground = darkMode ? DarkForeground : SystemColors.ControlText;
            root.BackColor = background;
            root.ForeColor = foreground;

            if (root is DataGridView grid)
            {
                grid.BackgroundColor = background;
                grid.GridColor = darkMode ? DarkBorder : SystemColors.ControlDark;
                grid.EnableHeadersVisualStyles = false;
                grid.DefaultCellStyle.BackColor = surface;
                grid.DefaultCellStyle.ForeColor = foreground;
                grid.DefaultCellStyle.SelectionBackColor =
                    darkMode ? DarkSelection : SystemColors.Highlight;
                grid.DefaultCellStyle.SelectionForeColor =
                    darkMode ? DarkForeground : SystemColors.HighlightText;
                grid.RowsDefaultCellStyle.BackColor = surface;
                grid.RowsDefaultCellStyle.ForeColor = foreground;
                grid.RowsDefaultCellStyle.SelectionBackColor =
                    darkMode ? DarkSelection : SystemColors.Highlight;
                grid.RowsDefaultCellStyle.SelectionForeColor =
                    darkMode ? DarkForeground : SystemColors.HighlightText;
                grid.AlternatingRowsDefaultCellStyle.BackColor =
                    darkMode ? DarkAlternate : Color.FromArgb(245, 245, 245);
                grid.AlternatingRowsDefaultCellStyle.ForeColor = foreground;
                grid.ColumnHeadersDefaultCellStyle.BackColor = background;
                grid.ColumnHeadersDefaultCellStyle.ForeColor = foreground;
                grid.RowHeadersDefaultCellStyle.BackColor = background;
                grid.RowHeadersDefaultCellStyle.ForeColor = foreground;
            }
            else if (root is Button button)
            {
                button.UseVisualStyleBackColor = false;
                button.FlatStyle = FlatStyle.Flat;
                button.BackColor = darkMode ? DarkSurface : SystemColors.Control;
                button.ForeColor = foreground;
                button.FlatAppearance.BorderColor =
                    darkMode ? DarkBorder : SystemColors.ControlDark;
            }
            else if (root is TextBoxBase textBox)
            {
                textBox.BackColor = surface;
                textBox.ForeColor = foreground;
            }
            else if (root is ListBox listBox)
            {
                listBox.BackColor = surface;
                listBox.ForeColor = foreground;
            }
            else if (root is SplitContainer splitContainer)
            {
                splitContainer.Panel1.BackColor = background;
                splitContainer.Panel2.BackColor = background;
            }

            if (root is ToolStrip toolStrip)
            {
                toolStrip.BackColor = darkMode ? DarkSurface : SystemColors.Control;
                toolStrip.ForeColor = foreground;
                toolStrip.Renderer = new ToolStripProfessionalRenderer(
                    new ThemeColorTable(darkMode));
                ApplyToolStripItems(toolStrip.Items, darkMode);
            }

            foreach (Control child in root.Controls)
            {
                Apply(child, darkMode);
            }
        }

        private static void ApplyToolStripItems(ToolStripItemCollection items, bool darkMode)
        {
            Color background = darkMode ? DarkSurface : SystemColors.Control;
            Color foreground = darkMode ? DarkForeground : SystemColors.ControlText;
            foreach (ToolStripItem item in items)
            {
                item.BackColor = background;
                item.ForeColor = foreground;
                if (item is ToolStripDropDownItem dropDownItem)
                {
                    dropDownItem.DropDown.BackColor = background;
                    dropDownItem.DropDown.ForeColor = foreground;
                    dropDownItem.DropDown.Renderer = new ToolStripProfessionalRenderer(
                        new ThemeColorTable(darkMode));
                    ApplyToolStripItems(dropDownItem.DropDownItems, darkMode);
                }
            }
        }

        private sealed class ThemeColorTable : ProfessionalColorTable
        {
            private readonly bool darkMode;

            public ThemeColorTable(bool darkMode)
            {
                this.darkMode = darkMode;
            }

            public override Color ToolStripDropDownBackground =>
                darkMode ? DarkSurface : base.ToolStripDropDownBackground;
            public override Color MenuItemBorder =>
                darkMode ? DarkBorder : base.MenuItemBorder;
            public override Color MenuItemSelected =>
                darkMode ? DarkSelection : base.MenuItemSelected;
            public override Color ToolStripBorder =>
                darkMode ? DarkBorder : base.ToolStripBorder;
            public override Color ToolStripGradientBegin =>
                darkMode ? DarkSurface : base.ToolStripGradientBegin;
            public override Color ToolStripGradientMiddle =>
                darkMode ? DarkSurface : base.ToolStripGradientMiddle;
            public override Color ToolStripGradientEnd =>
                darkMode ? DarkSurface : base.ToolStripGradientEnd;
            public override Color MenuItemSelectedGradientBegin =>
                darkMode ? DarkSelection : base.MenuItemSelectedGradientBegin;
            public override Color MenuItemSelectedGradientEnd =>
                darkMode ? DarkSelection : base.MenuItemSelectedGradientEnd;
            public override Color MenuItemPressedGradientBegin =>
                darkMode ? DarkSelection : base.MenuItemPressedGradientBegin;
            public override Color MenuItemPressedGradientEnd =>
                darkMode ? DarkSelection : base.MenuItemPressedGradientEnd;
            public override Color ImageMarginGradientBegin =>
                darkMode ? DarkSurface : base.ImageMarginGradientBegin;
            public override Color ImageMarginGradientMiddle =>
                darkMode ? DarkSurface : base.ImageMarginGradientMiddle;
            public override Color ImageMarginGradientEnd =>
                darkMode ? DarkSurface : base.ImageMarginGradientEnd;
        }
    }
}

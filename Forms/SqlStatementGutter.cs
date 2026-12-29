using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Oraclover;

internal sealed class SqlStatementGutter : Panel
{
    private readonly SqlEditor editor;
    private readonly List<Button> buttons = new List<Button>();
    private readonly ToolTip toolTip = new ToolTip();
    private List<SqlStatementSpan> statements = new List<SqlStatementSpan>();

    public event Action<SqlStatementSpan>? RunStatement;

    public SqlStatementGutter(SqlEditor editor)
    {
        this.editor = editor;
        Dock = DockStyle.Left;
        Width = Math.Max(1, editor.Font.Height * 4 / 5);
        editor.TextChanged += (_, _) => Rebuild();
        editor.ViewportChanged += (_, _) => PositionButtons();
        editor.Resize += (_, _) => PositionButtons();
        editor.FontChanged += (_, _) => PositionButtons();
        editor.HandleCreated += (_, _) => PositionButtons();
        editor.SelectionChanged += (_, _) =>
        {
            if (!editor.ApplyingHighlight) PositionButtons();
        };
        Rebuild();
    }

    private void Rebuild()
    {
        statements = SqlStatementParser.Split(editor.Text);
        while (buttons.Count > statements.Count)
        {
            int last = buttons.Count - 1;
            buttons[last].Dispose();
            buttons.RemoveAt(last);
        }
        while (buttons.Count < statements.Count)
        {
            int index = buttons.Count;
            Button button = new PlayButton
            {
                AccessibleName = $"Run SQL statement {index + 1}",
                TabStop = true,
                FlatStyle = FlatStyle.Flat,
                BackColor = editor.BackColor,
                ForeColor = editor.ForeColor,
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderSize = 0;
            toolTip.SetToolTip(button, $"Run statement {index + 1}");
            button.Click += (_, _) => RunStatement?.Invoke(statements[index]);
            buttons.Add(button);
            Controls.Add(button);
        }
        PositionButtons();
    }

    private void PositionButtons()
    {
        if (!editor.IsHandleCreated) return;
        Dictionary<int, int> counts = new Dictionary<int, int>();
        int maxWidth = Math.Max(1, editor.Font.Height * 4 / 5);
        for (int i = 0; i < statements.Count; i++)
        {
            int line = editor.GetLineFromCharIndex(statements[i].Start);
            counts.TryGetValue(line, out int column);
            counts[line] = column + 1;
            int y = editor.GetPositionFromCharIndex(statements[i].Start).Y;
            int size = GetLineButtonSize(line, y);
            buttons[i].SetBounds(column * size, y, size, size);
            buttons[i].Visible = y + size > 0 && y < editor.ClientSize.Height;
            maxWidth = Math.Max(maxWidth, (column + 1) * size);
        }
        Width = maxWidth;
    }

    private int GetLineButtonSize(int line, int y)
    {
        int next = editor.GetFirstCharIndexFromLine(line + 1);
        if (next >= 0)
        {
            int height = editor.GetPositionFromCharIndex(next).Y - y;
            if (height > 0) return Math.Min(editor.Font.Height, height);
        }
        if (line > 0)
        {
            int previous = editor.GetFirstCharIndexFromLine(line - 1);
            if (previous >= 0)
            {
                int height = y - editor.GetPositionFromCharIndex(previous).Y;
                if (height > 0) return Math.Min(editor.Font.Height, height);
            }
        }
        return Math.Max(1, editor.Font.Height * 4 / 5);
    }

    private sealed class PlayButton : Button
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int height = Math.Max(1, ClientSize.Height * 3 / 5);
            int width = Math.Max(1, height * 3 / 4);
            int left = (ClientSize.Width - width) / 2;
            int top = (ClientSize.Height - height) / 2;
            Point[] triangle =
            {
                new Point(left, top),
                new Point(left, top + height - 1),
                new Point(left + width - 1, top + height / 2)
            };
            using SolidBrush brush = new SolidBrush(Enabled ? ForeColor : SystemColors.GrayText);
            e.Graphics.FillPolygon(brush, triangle);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) toolTip.Dispose();
        base.Dispose(disposing);
    }
}

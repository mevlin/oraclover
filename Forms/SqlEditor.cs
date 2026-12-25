using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Oraclover;

internal sealed class SqlEditor : RichTextBox
{
    private const int WmSetRedraw = 0x000B;
    private const int WmPaste = 0x0302;
    private const int WmImeStartComposition = 0x010D;
    private const int WmImeEndComposition = 0x010E;
    private const int EmGetOleInterface = 0x043C;
    private const int EmGetScrollPos = 0x04DD;
    private const int EmSetScrollPos = 0x04DE;
    private const int TomSuspend = -9999995;
    private const int TomResume = -9999994;
    private readonly System.Windows.Forms.Timer highlightTimer =
        new System.Windows.Forms.Timer { Interval = 150 };
    private bool highlightingAvailable = true;
    private bool composingText;

    public SqlEditor()
    {
        AcceptsTab = true;
        DetectUrls = false;
        RichTextShortcutsEnabled = false;
        ScrollBars = RichTextBoxScrollBars.Both;
        WordWrap = false;
        AccessibleName = "SQL editor";
        AccessibleDescription = "Enter one Oracle SQL statement. Press Control+Enter to run.";
        highlightTimer.Tick += (_, _) =>
        {
            highlightTimer.Stop();
            try
            {
                HighlightNow();
            }
            catch (Exception ex) when (ex is COMException or InvalidOperationException or InvalidCastException)
            {
                highlightingAvailable = false;
                AppErrorLog.Write(ex, "Applying SQL syntax highlighting");
                MessageBox.Show(this, "Syntax highlighting is unavailable. You can continue editing SQL.",
                    "SQL worksheet", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        ScheduleHighlight();
    }

    protected override void OnBackColorChanged(EventArgs e)
    {
        base.OnBackColorChanged(e);
        ScheduleHighlight();
    }

    protected override void OnForeColorChanged(EventArgs e)
    {
        base.OnForeColorChanged(e);
        ScheduleHighlight();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ScheduleHighlight();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmImeStartComposition)
        {
            composingText = true;
            highlightTimer.Stop();
        }
        if (m.Msg == WmPaste)
        {
            Paste(DataFormats.GetFormat(DataFormats.UnicodeText));
            return;
        }
        base.WndProc(ref m);
        if (m.Msg == WmImeEndComposition)
        {
            composingText = false;
            ScheduleHighlight();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) highlightTimer.Dispose();
        base.Dispose(disposing);
    }

    private void ScheduleHighlight()
    {
        if (!highlightingAvailable || composingText || !IsHandleCreated || IsDisposed) return;
        highlightTimer.Stop();
        highlightTimer.Start();
    }

    internal void HighlightNow()
    {
        if (!IsHandleCreated || IsDisposed) return;

        string text = Text;
        var spans = SqlSyntaxHighlighter.GetSpans(text);
        int selectionStart = SelectionStart;
        int selectionLength = SelectionLength;
        Point scrollPosition = default;
        SendMessage(Handle, EmGetScrollPos, IntPtr.Zero, ref scrollPosition);

        IntPtr ole = IntPtr.Zero;
        if (SendMessage(Handle, EmGetOleInterface, IntPtr.Zero, out ole) == IntPtr.Zero ||
            ole == IntPtr.Zero)
            throw new InvalidOperationException("The SQL editor does not support undo-safe formatting.");

        object? documentObject = null;
        bool undoSuspended = false;
        bool redrawSuspended = false;
        try
        {
            documentObject = Marshal.GetObjectForIUnknown(ole);
            ITextDocument document = (ITextDocument)documentObject;
            Marshal.ThrowExceptionForHR(document.Undo(TomSuspend, out _));
            undoSuspended = true;
            if (Visible)
            {
                SendMessage(Handle, WmSetRedraw, IntPtr.Zero, IntPtr.Zero);
                redrawSuspended = true;
            }

            SelectAll();
            SelectionColor = ForeColor;
            bool dark = BackColor.GetBrightness() < 0.5F;
            Color keyword = EnsureContrast(dark ? Color.FromArgb(86, 156, 214) : Color.FromArgb(0, 70, 160));
            Color literal = EnsureContrast(dark ? Color.FromArgb(206, 145, 120) : Color.FromArgb(163, 21, 21));
            Color comment = EnsureContrast(dark ? Color.FromArgb(106, 153, 85) : Color.FromArgb(0, 110, 0));
            foreach (SqlHighlightSpan span in spans)
            {
                Select(span.Start, span.Length);
                SelectionColor = span.Kind switch
                {
                    SqlHighlightKind.Keyword => keyword,
                    SqlHighlightKind.String => literal,
                    _ => comment
                };
            }
        }
        finally
        {
            try
            {
                Select(selectionStart, selectionLength);
                SendMessage(Handle, EmSetScrollPos, IntPtr.Zero, ref scrollPosition);
            }
            finally
            {
                try
                {
                    if (undoSuspended)
                        Marshal.ThrowExceptionForHR(((ITextDocument)documentObject!).Undo(TomResume, out _));
                }
                finally
                {
                    if (redrawSuspended)
                    {
                        SendMessage(Handle, WmSetRedraw, new IntPtr(1), IntPtr.Zero);
                        Invalidate();
                    }
                    try
                    {
                        if (documentObject != null) Marshal.ReleaseComObject(documentObject);
                    }
                    finally
                    {
                        Marshal.Release(ole);
                    }
                }
            }
        }
    }

    private Color EnsureContrast(Color color)
    {
        Color target = ThemeManager.GetReadableTextColor(BackColor);
        for (int step = 0; step < 20 && ContrastRatio(color, BackColor) < 4.5; step++)
        {
            color = Color.FromArgb(
                (color.R * 4 + target.R) / 5,
                (color.G * 4 + target.G) / 5,
                (color.B * 4 + target.B) / 5);
        }
        return ContrastRatio(color, BackColor) >= 4.5 ? color : target;
    }

    private static double ContrastRatio(Color first, Color second)
    {
        static double Luminance(Color color)
        {
            static double Linear(byte component)
            {
                double value = component / 255.0;
                return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
        }
        double a = Luminance(first);
        double b = Luminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, ref Point point);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, out IntPtr result);

    [ComImport]
    [Guid("8CC497C0-A1DF-11CE-8098-00AA0047BE5D")]
    [InterfaceType(ComInterfaceType.InterfaceIsDual)]
    private interface ITextDocument
    {
        void GetName();
        void GetSelection();
        void GetStoryCount();
        void GetStoryRanges();
        void GetSaved();
        void SetSaved();
        void GetDefaultTabStop();
        void SetDefaultTabStop();
        void New();
        void Open();
        void Save();
        void Freeze();
        void Unfreeze();
        void BeginEditCollection();
        void EndEditCollection();
        [PreserveSig]
        int Undo(int count, out int actualCount);
    }
}

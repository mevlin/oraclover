using System;
using System.Collections.Generic;
using System.Diagnostics;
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
    private bool applyingHighlight;
    private string? highlightedText;
    private List<SqlHighlightSpan>? highlightedSpans;
    private string? pendingText;
    private List<SqlHighlightSpan>? pendingSpans;
    private List<SqlHighlightChange>? pendingChanges;
    private int pendingIndex;
    internal bool ApplyingHighlight => applyingHighlight;
    public event EventHandler? ViewportChanged;

    public SqlEditor()
    {
        AcceptsTab = true;
        DetectUrls = false;
        RichTextShortcutsEnabled = false;
        ScrollBars = RichTextBoxScrollBars.Both;
        WordWrap = false;
        AccessibleName = "SQL editor";
        AccessibleDescription = "Separate SQL statements with semicolons. Press Control+Enter to run the current statement.";
        highlightTimer.Tick += (_, _) =>
        {
            highlightTimer.Stop();
            try
            {
                if (pendingChanges == null) PrepareHighlight();
                ApplyHighlightBatch(TimeSpan.FromMilliseconds(12));
                if (pendingChanges != null)
                {
                    highlightTimer.Interval = 15;
                    highlightTimer.Start();
                }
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
        if (!applyingHighlight) ScheduleHighlight();
    }

    protected override void OnBackColorChanged(EventArgs e)
    {
        base.OnBackColorChanged(e);
        if (!applyingHighlight)
        {
            InvalidateHighlight();
            ScheduleHighlight();
        }
    }

    protected override void OnForeColorChanged(EventArgs e)
    {
        base.OnForeColorChanged(e);
        if (!applyingHighlight)
        {
            InvalidateHighlight();
            ScheduleHighlight();
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        InvalidateHighlight();
        ScheduleHighlight();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmImeStartComposition)
        {
            composingText = true;
            highlightTimer.Stop();
            CancelPendingHighlight();
        }
        if (m.Msg == WmPaste)
        {
            Paste(DataFormats.GetFormat(DataFormats.UnicodeText));
            return;
        }
        base.WndProc(ref m);
        if (m.Msg is 0x00B6 or 0x0115 or 0x020A or 0x0114 or 0x0100 or 0x020E)
            ViewportChanged?.Invoke(this, EventArgs.Empty);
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
        CancelPendingHighlight();
        highlightTimer.Stop();
        highlightTimer.Interval = 150;
        highlightTimer.Start();
    }

    internal void HighlightNow()
    {
        if (!IsHandleCreated || IsDisposed) return;
        highlightTimer.Stop();
        CancelPendingHighlight();
        PrepareHighlight();
        ApplyHighlightBatch(Timeout.InfiniteTimeSpan);
    }

    private void InvalidateHighlight()
    {
        highlightedText = null;
        highlightedSpans = null;
        CancelPendingHighlight();
    }

    private void CancelPendingHighlight()
    {
        if (pendingChanges != null)
        {
            highlightedText = null;
            highlightedSpans = null;
        }
        pendingText = null;
        pendingSpans = null;
        pendingChanges = null;
        pendingIndex = 0;
    }

    private void PrepareHighlight()
    {
        pendingText = Text;
        pendingSpans = SqlSyntaxHighlighter.GetSpans(pendingText);
        pendingChanges = SqlSyntaxHighlighter.GetChanges(
            highlightedText, highlightedSpans, pendingText, pendingSpans);
        pendingIndex = 0;
    }

    private void ApplyHighlightBatch(TimeSpan timeBudget)
    {
        if (pendingChanges == null || pendingText == null || pendingSpans == null) return;
        if (pendingChanges.Count == 0)
        {
            CompleteHighlight();
            return;
        }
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
        applyingHighlight = true;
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

            bool dark = BackColor.GetBrightness() < 0.5F;
            Color keyword = EnsureContrast(dark ? Color.FromArgb(86, 156, 214) : Color.FromArgb(0, 70, 160));
            Color literal = EnsureContrast(dark ? Color.FromArgb(206, 145, 120) : Color.FromArgb(163, 21, 21));
            Color comment = EnsureContrast(dark ? Color.FromArgb(106, 153, 85) : Color.FromArgb(0, 110, 0));
            Stopwatch elapsed = Stopwatch.StartNew();
            do
            {
                SqlHighlightChange change = pendingChanges[pendingIndex++];
                Select(change.Start, change.Length);
                SelectionColor = change.Kind switch
                {
                    SqlHighlightKind.Keyword => keyword,
                    SqlHighlightKind.String => literal,
                    SqlHighlightKind.Comment => comment,
                    _ => ForeColor
                };
            }
            while (pendingIndex < pendingChanges.Count &&
                   (timeBudget == Timeout.InfiniteTimeSpan || elapsed.Elapsed < timeBudget));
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
                        try { Marshal.Release(ole); }
                        finally { applyingHighlight = false; }
                    }
                }
            }
        }
        if (pendingIndex == pendingChanges.Count) CompleteHighlight();
    }

    private void CompleteHighlight()
    {
        highlightedText = pendingText;
        highlightedSpans = pendingSpans;
        pendingText = null;
        pendingSpans = null;
        pendingChanges = null;
        pendingIndex = 0;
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

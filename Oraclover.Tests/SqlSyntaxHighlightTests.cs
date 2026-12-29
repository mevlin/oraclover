using System.Drawing;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Oraclover.Tests;

public class SqlSyntaxHighlightTests
{
    [Fact]
    public void RecognizesKeywordsCommentsAndOracleStringsWithoutHighlightingTheirContents()
    {
        string sql = "SeLeCt \"FROM\", :select, q'[it's -- SELECT]', " +
            "nq'<a ' WHERE>' FROM t -- UPDATE\n" +
            "WHERE x = N'it''s SELECT' /* DELETE\nFROM */";

        var actual = SqlSyntaxHighlighter.GetSpans(sql)
            .Select(span => (sql.Substring(span.Start, span.Length), span.Kind))
            .ToArray();

        Assert.Equal(new[]
        {
            ("SeLeCt", SqlHighlightKind.Keyword),
            ("q'[it's -- SELECT]'", SqlHighlightKind.String),
            ("nq'<a ' WHERE>'", SqlHighlightKind.String),
            ("FROM", SqlHighlightKind.Keyword),
            ("-- UPDATE", SqlHighlightKind.Comment),
            ("WHERE", SqlHighlightKind.Keyword),
            ("N'it''s SELECT'", SqlHighlightKind.String),
            ("/* DELETE\nFROM */", SqlHighlightKind.Comment)
        }, actual);
    }

    [Theory]
    [InlineData("'unfinished SELECT", (int)SqlHighlightKind.String)]
    [InlineData("q'[unfinished ' SELECT", (int)SqlHighlightKind.String)]
    [InlineData("/* unfinished SELECT", (int)SqlHighlightKind.Comment)]
    public void HighlightsUnterminatedTokensToEndOfInput(string sql, int kind)
    {
        SqlHighlightSpan span = Assert.Single(SqlSyntaxHighlighter.GetSpans(sql));
        Assert.Equal(new SqlHighlightSpan(0, sql.Length, (SqlHighlightKind)kind), span);
    }

    [Theory]
    [InlineData("SELECT x FROM t", "SELECT xy FROM t")]
    [InlineData("SELECT x FROM t", "SELECT /*x FROM t")]
    [InlineData("SELECT /*x FROM t", "SELECT x FROM t")]
    [InlineData("SELECT 'abc' FROM t", "SELECT 'ab''c' FROM t")]
    [InlineData("SELECT x FROM t", "SELECT :from FROM t")]
    [InlineData("SELECT x FROM t", "SELECT  FROM t")]
    public void IncrementalChangesProduceTheSameColorsAsFullHighlight(string before, string after)
    {
        var oldSpans = SqlSyntaxHighlighter.GetSpans(before);
        var newSpans = SqlSyntaxHighlighter.GetSpans(after);
        var changes = SqlSyntaxHighlighter.GetChanges(before, oldSpans, after, newSpans);
        SqlHighlightKind?[] oldColors = Colors(before, oldSpans);
        SqlHighlightKind?[] actual = new SqlHighlightKind?[after.Length];
        int prefix = 0, suffix = 0;
        while (prefix < before.Length && prefix < after.Length && before[prefix] == after[prefix]) prefix++;
        while (suffix < before.Length - prefix && suffix < after.Length - prefix &&
               before[^(suffix + 1)] == after[^(suffix + 1)]) suffix++;
        Array.Copy(oldColors, actual, prefix);
        Array.Copy(oldColors, before.Length - suffix, actual, after.Length - suffix, suffix);
        foreach (SqlHighlightChange change in changes)
            Array.Fill(actual, change.Kind, change.Start, change.Length);

        Assert.Equal(Colors(after, newSpans), actual);
    }

    [Fact]
    public void SmallEditDoesNotRecolorTheWholeDocument()
    {
        string before = string.Concat(Enumerable.Repeat("SELECT x FROM t;\n", 1000));
        string after = before.Insert(before.Length / 2, "x");
        var changes = SqlSyntaxHighlighter.GetChanges(before, SqlSyntaxHighlighter.GetSpans(before),
            after, SqlSyntaxHighlighter.GetSpans(after));

        Assert.True(changes.Sum(change => change.Length) < 30);
    }

    private static SqlHighlightKind?[] Colors(string text, IEnumerable<SqlHighlightSpan> spans)
    {
        SqlHighlightKind?[] colors = new SqlHighlightKind?[text.Length];
        foreach (SqlHighlightSpan span in spans)
            Array.Fill(colors, span.Kind, span.Start, span.Length);
        return colors;
    }

    [Fact]
    public void HighlightingPreservesTextSelectionAndUndo()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                using SqlEditor editor = new SqlEditor();
                editor.CreateControl();
                editor.Text = "SELECT 'x' -- comment \U0001F331";
                editor.ClearUndo();
                editor.Select(editor.TextLength, 0);
                editor.SelectedText = "\nFROM dual";
                string text = editor.Text;
                Assert.True(editor.CanUndo);
                editor.Select(3, 5);

                editor.HighlightNow();

                Assert.Equal(text, editor.Text);
                Assert.Equal(3, editor.SelectionStart);
                Assert.Equal(5, editor.SelectionLength);
                editor.Select(0, 6);
                Color keyword = editor.SelectionColor;
                editor.Select(7, 3);
                Color literal = editor.SelectionColor;
                editor.Select(11, 10);
                Color comment = editor.SelectionColor;
                editor.Select(text.IndexOf("FROM", StringComparison.Ordinal), 4);
                Assert.Equal(keyword.ToArgb(), editor.SelectionColor.ToArgb());
                Assert.NotEqual(keyword.ToArgb(), literal.ToArgb());
                Assert.NotEqual(keyword.ToArgb(), comment.ToArgb());
                Assert.True(editor.CanUndo);
                editor.Undo();
                Assert.Equal("SELECT 'x' -- comment \U0001F331", editor.Text);
                Assert.True(editor.CanRedo);
                editor.Redo();
                Assert.Equal(text, editor.Text);

                editor.BackColor = Color.FromArgb(30, 30, 30);
                editor.ForeColor = Color.White;
                editor.Select(2, 3);
                editor.HighlightNow();
                Assert.Equal(2, editor.SelectionStart);
                Assert.Equal(3, editor.SelectionLength);
                editor.Select(0, 6);
                Assert.NotEqual(keyword.ToArgb(), editor.SelectionColor.ToArgb());
                Assert.Equal(text, editor.Text);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public void EditingCommentAndKeywordRecolorsAffectedText()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                using SqlEditor editor = new SqlEditor();
                editor.CreateControl();
                editor.Text = "SELECT x FROM t";
                editor.HighlightNow();
                editor.Select(0, 6);
                Color keyword = editor.SelectionColor;

                editor.Select(7, 0);
                editor.SelectedText = "/*";
                editor.HighlightNow();
                editor.Select(editor.Text.IndexOf("FROM", StringComparison.Ordinal), 4);
                Assert.NotEqual(keyword.ToArgb(), editor.SelectionColor.ToArgb());

                editor.Select(7, 2);
                editor.SelectedText = "";
                editor.HighlightNow();
                editor.Select(editor.Text.IndexOf("FROM", StringComparison.Ordinal), 4);
                Assert.Equal(keyword.ToArgb(), editor.SelectionColor.ToArgb());

                editor.Select(3, 0);
                editor.SelectedText = "x";
                editor.HighlightNow();
                editor.Select(0, 7);
                Assert.Equal(editor.ForeColor.ToArgb(), editor.SelectionColor.ToArgb());
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public void HighlightingPreservesScrollPositionInLongDocument()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                const int emLineScroll = 0x00B6;
                const int emGetFirstVisibleLine = 0x00CE;
                using Form form = new Form { Size = new Size(500, 300) };
                using SqlEditor editor = new SqlEditor { Dock = DockStyle.Fill };
                form.Controls.Add(editor);
                form.Show();
                editor.Text = string.Concat(Enumerable.Repeat("SELECT 'value' FROM dual;\n", 300));
                editor.Select(0, 0);
                SendMessage(editor.Handle, emLineScroll, IntPtr.Zero, new IntPtr(100));
                int firstLine = (int)SendMessage(editor.Handle, emGetFirstVisibleLine, IntPtr.Zero, IntPtr.Zero);
                Assert.True(firstLine > 0);

                editor.HighlightNow();

                Assert.Equal(firstLine, (int)SendMessage(editor.Handle, emGetFirstVisibleLine, IntPtr.Zero, IntPtr.Zero));
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public void WorksheetAutomaticallyHighlightsTextAndUpdatesForTheme()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                using SqlWorksheetForm worksheet = new SqlWorksheetForm("not a connection");
                FieldInfo field = typeof(SqlWorksheetForm).GetField(
                    "sqlEditor", BindingFlags.Instance | BindingFlags.NonPublic)!;
                SqlEditor editor = Assert.IsType<SqlEditor>(field.GetValue(worksheet));
                _ = editor.Handle;
                editor.Text = "SELECT 'sample' FROM dual";
                Color lightKeyword = WaitForHighlight(editor);

                ThemeManager.Apply(worksheet, new ThemeProfile
                {
                    Background = "#1C1C1C",
                    Surface = "#292929",
                    Foreground = "#F0F0F0"
                });
                WaitForHighlight(editor, lightKeyword);
                Assert.Equal("SELECT 'sample' FROM dual", editor.Text);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public void LargeDocumentEventuallyHighlightsAfterAnotherEdit()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                using SqlEditor editor = new SqlEditor();
                editor.CreateControl();
                editor.Text = string.Concat(Enumerable.Repeat("SELECT 'value' FROM dual;\n", 400));
                WaitForHighlight(editor);
                editor.Select(0, 0);
                editor.SelectedText = "-- added\n";

                Stopwatch timeout = Stopwatch.StartNew();
                while (timeout.Elapsed < TimeSpan.FromSeconds(10))
                {
                    Application.DoEvents();
                    editor.Select(editor.Text.LastIndexOf("FROM", StringComparison.Ordinal), 4);
                    if (editor.SelectionColor.ToArgb() != editor.ForeColor.ToArgb()) return;
                    Thread.Sleep(10);
                }
                throw new TimeoutException("The end of the SQL document was not highlighted.");
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public void StatementGutterRunsTheClickedStatementAndTracksEdits()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                using Form form = new Form { Size = new Size(500, 300) };
                using SqlEditor editor = new SqlEditor { Dock = DockStyle.Fill };
                using SqlStatementGutter gutter = new SqlStatementGutter(editor);
                form.Controls.Add(editor);
                form.Controls.Add(gutter);
                form.Show();
                editor.Text = "SELECT 1 FROM dual; SELECT 2 FROM dual;\nDELETE FROM t";
                Application.DoEvents();

                Assert.Equal(3, gutter.Controls.Count);
                Button first = Assert.IsAssignableFrom<Button>(gutter.Controls[0]);
                Button second = Assert.IsAssignableFrom<Button>(gutter.Controls[1]);
                Button third = Assert.IsAssignableFrom<Button>(gutter.Controls[2]);
                Assert.True(second.Left > first.Left);
                Assert.True(third.Top > first.Top);
                SqlStatementSpan? clicked = null;
                gutter.RunStatement += statement => clicked = statement;
                second.PerformClick();
                Assert.Equal("SELECT 2 FROM dual", clicked!.Value.Text);

                editor.Select(editor.Text.IndexOf("2", StringComparison.Ordinal), 1);
                editor.SelectedText = "42";
                Assert.Same(first, gutter.Controls[0]);
                Assert.Same(second, gutter.Controls[1]);
                Assert.Same(third, gutter.Controls[2]);
                second.PerformClick();
                Assert.Equal("SELECT 42 FROM dual", clicked!.Value.Text);

                editor.Text = "SELECT 3 FROM dual";
                Assert.Single(gutter.Controls.Cast<Control>());
                Assert.Same(first, gutter.Controls[0]);
                Assert.True(second.IsDisposed);
                Assert.True(third.IsDisposed);
                first.PerformClick();
                Assert.Equal("SELECT 3 FROM dual", clicked!.Value.Text);

                editor.Text = string.Concat(Enumerable.Repeat("SELECT 1 FROM dual;\n", 50));
                editor.Select(0, 0);
                SendMessage(editor.Handle, 0x00B6, IntPtr.Zero, new IntPtr(20));
                Application.DoEvents();
                Assert.False(gutter.Controls[0].Visible);
                Assert.True(gutter.Controls[20].Visible);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public void StatementGutterPlayIconFitsWithinLineAtDifferentFontSizes()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                using Form form = new Form { Size = new Size(500, 300) };
                using SqlEditor editor = new SqlEditor { Dock = DockStyle.Fill };
                using SqlStatementGutter gutter = new SqlStatementGutter(editor);
                form.Controls.Add(editor);
                form.Controls.Add(gutter);
                form.Show();
                editor.Text = "SELECT 1 FROM dual;\nSELECT 2 FROM dual";
                foreach (float fontSize in new[] { 9F, 18F })
                {
                    using Font font = new Font("Consolas", fontSize);
                    editor.Font = font;
                    Application.DoEvents();
                    Button first = Assert.IsAssignableFrom<Button>(gutter.Controls[0]);
                    Button second = Assert.IsAssignableFrom<Button>(gutter.Controls[1]);
                    Assert.Equal(first.Width, first.Height);
                    Assert.True(first.Height <= editor.Font.Height);
                    Assert.True(first.Bottom <= second.Top,
                        $"Font {fontSize}: first {first.Bounds}, second {second.Bounds}, editor font height {editor.Font.Height}.");

                    first.ForeColor = Color.Magenta;
                    first.BackColor = Color.White;
                    using Bitmap bitmap = new Bitmap(first.Width, first.Height);
                    first.DrawToBitmap(bitmap, first.ClientRectangle);
                    var pixels = new List<Point>();
                    for (int y = 0; y < bitmap.Height; y++)
                        for (int x = 0; x < bitmap.Width; x++)
                            if (bitmap.GetPixel(x, y).ToArgb() == Color.Magenta.ToArgb())
                                pixels.Add(new Point(x, y));
                    Assert.NotEmpty(pixels);
                    Assert.All(pixels, p =>
                        Assert.True(p.X > 0 && p.X < bitmap.Width - 1 &&
                            p.Y > 0 && p.Y < bitmap.Height - 1));
                    Assert.True(pixels.Max(p => p.Y) - pixels.Min(p => p.Y) + 1 <= first.Height * 3 / 5);
                }
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public void WorksheetEditorCanBeResizedWithSplitter()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                using SqlWorksheetForm worksheet = new SqlWorksheetForm("not a connection");
                worksheet.Show();
                Application.DoEvents();
                SplitContainer split = Assert.IsType<SplitContainer>(
                    Assert.IsType<TableLayoutPanel>(Assert.Single(worksheet.Controls.Cast<Control>()))
                        .GetControlFromPosition(0, 0));
                FieldInfo field = typeof(SqlWorksheetForm).GetField(
                    "sqlEditor", BindingFlags.Instance | BindingFlags.NonPublic)!;
                SqlEditor editor = Assert.IsType<SqlEditor>(field.GetValue(worksheet));
                int height = editor.Height;
                split.SplitterDistance += 80;
                Application.DoEvents();
                Assert.True(editor.Height >= height + 75);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private static Color WaitForHighlight(SqlEditor editor, Color? previous = null)
    {
        Stopwatch timeout = Stopwatch.StartNew();
        while (timeout.Elapsed < TimeSpan.FromSeconds(3))
        {
            Application.DoEvents();
            editor.Select(0, 6);
            Color color = editor.SelectionColor;
            if (color.ToArgb() != editor.ForeColor.ToArgb() &&
                (!previous.HasValue || color.ToArgb() != previous.Value.ToArgb()))
                return color;
            Thread.Sleep(20);
        }
        throw new TimeoutException("SQL highlighting did not update.");
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
}

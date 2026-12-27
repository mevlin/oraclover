using System.Runtime.ExceptionServices;
using System.Text;
using System.Windows.Forms;

namespace Oraclover.Tests;

public class CsvGridExporterTests
{
    [Fact]
    public void ExportsVisibleColumnsAndRowsWithCsvEscaping()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                using DataGridView grid = new DataGridView { AllowUserToAddRows = true };
                grid.Columns.Add("name", "Name");
                grid.Columns.Add("hidden", "Hidden");
                grid.Columns.Add("rowid", "Row ID");
                grid.Columns.Add("note", "Note");
                grid.Columns["hidden"]!.Visible = false;
                grid.Rows.Add("A,B", "secret", "rid1", "=1+1");
                grid.Rows.Add("a\"b", "secret", "rid2", DBNull.Value);

                using StringWriter writer = new StringWriter();
                var columns = CsvGridExporter.GetColumns(grid, "rowid");
                CsvGridExporter.Write(writer, grid, columns);

                Assert.Equal(
                    $"\"Name\",\"Note\"{Environment.NewLine}" +
                    $"\"A,B\",\"'=1+1\"{Environment.NewLine}" +
                    $"\"a\"\"b\",\"\"{Environment.NewLine}",
                    writer.ToString());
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FileExportPreservesDestinationOnFailureAndReplacesItOnSuccess(bool destinationExists)
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            string directory = Path.Combine(Path.GetTempPath(), $"oraclover-csv-{Guid.NewGuid():N}");
            string path = Path.Combine(directory, "export.csv");
            try
            {
                Directory.CreateDirectory(directory);
                if (destinationExists) File.WriteAllText(path, "original");
                using DataGridView grid = new DataGridView { AllowUserToAddRows = false };
                grid.Columns.Add("value", "Value");
                grid.Rows.Add(new ThrowingValue());
                var columns = CsvGridExporter.GetColumns(grid, null);

                Assert.Throws<InvalidOperationException>(
                    () => CsvGridExporter.WriteToFile(path, grid, columns));
                if (destinationExists)
                    Assert.Equal("original", File.ReadAllText(path));
                else
                    Assert.False(File.Exists(path));
                Assert.Equal(destinationExists ? 1 : 0, Directory.GetFiles(directory).Length);

                grid.Rows[0].Cells[0].Value = "example";
                CsvGridExporter.WriteToFile(path, grid, columns);
                byte[] expected = Encoding.UTF8.GetPreamble()
                    .Concat(Encoding.UTF8.GetBytes($"\"Value\"{Environment.NewLine}\"example\"{Environment.NewLine}"))
                    .ToArray();
                Assert.Equal(expected, File.ReadAllBytes(path));
                Assert.Single(Directory.GetFiles(directory));

                using (FileStream locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    Assert.Throws<IOException>(
                        () => CsvGridExporter.WriteToFile(path, grid, columns));
                }
                Assert.Equal(expected, File.ReadAllBytes(path));
                Assert.Single(Directory.GetFiles(directory));
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                try
                {
                    if (Directory.Exists(directory))
                    {
                        foreach (string file in Directory.GetFiles(directory)) File.Delete(file);
                        Directory.Delete(directory);
                    }
                }
                catch (Exception ex)
                {
                    failure ??= ex;
                }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed class ThrowingValue
    {
        public override string ToString() => throw new InvalidOperationException("Simulated export failure");
    }
}

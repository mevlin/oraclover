using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace Oraclover;

internal static class CsvGridExporter
{
    public static List<DataGridViewColumn> GetColumns(DataGridView grid, string? rowIdColumnName)
    {
        List<DataGridViewColumn> columns = new List<DataGridViewColumn>();
        foreach (DataGridViewColumn column in grid.Columns)
        {
            if (column.Visible &&
                !string.Equals(column.Name, rowIdColumnName, StringComparison.Ordinal))
            {
                columns.Add(column);
            }
        }
        return columns;
    }

    public static void Write(
        TextWriter writer,
        DataGridView grid,
        List<DataGridViewColumn> columns)
    {
        writer.WriteLine(string.Join(",", columns.ConvertAll(column => CsvValue.Escape(column.HeaderText))));
        foreach (DataGridViewRow row in grid.Rows)
        {
            if (row.IsNewRow) continue;

            List<string> values = new List<string>(columns.Count);
            foreach (DataGridViewColumn column in columns)
            {
                values.Add(CsvValue.Escape(row.Cells[column.Index].Value));
            }
            writer.WriteLine(string.Join(",", values));
        }
    }

    public static void WriteToFile(
        string path,
        DataGridView grid,
        List<DataGridViewColumn> columns)
    {
        string fullPath = Path.GetFullPath(path);
        string directory = Path.GetDirectoryName(fullPath)!;
        string temporaryPath = Path.Combine(directory, $".oraclover-{Guid.NewGuid():N}.tmp");
        bool temporaryFileCreated = false;
        try
        {
            using (FileStream stream = new FileStream(
                temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                temporaryFileCreated = true;
                using StreamWriter writer = new StreamWriter(stream, new UTF8Encoding(true));
                Write(writer, grid, columns);
            }

            if (File.Exists(fullPath))
                File.Replace(temporaryPath, fullPath, null);
            else
                File.Move(temporaryPath, fullPath);
        }
        finally
        {
            if (temporaryFileCreated && File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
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
}

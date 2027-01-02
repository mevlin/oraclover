using System.Data;
using System.Data.Common;

namespace Oraclover;

internal static class TableRowReader
{
    internal static async Task<(int FetchedRows, bool HasMoreRows)> ReadAsync(
        DbDataReader reader,
        DataTable table,
        int? rowLimit,
        CancellationToken cancellationToken)
    {
        for (int i = 0; i < reader.FieldCount; i++)
        {
            table.Columns.Add(reader.GetName(i), reader.GetFieldType(i));
        }

        int fetchedRows = 0;
        bool hasMoreRows = false;
        object[] values = new object[reader.FieldCount];
        table.BeginLoadData();
        while (await reader.ReadAsync(cancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            fetchedRows++;
            if (rowLimit.HasValue && fetchedRows > rowLimit.Value)
            {
                hasMoreRows = true;
                break;
            }

            reader.GetValues(values);
            DataRow row = table.Rows.Add(values);
            row.AcceptChanges();
        }
        cancellationToken.ThrowIfCancellationRequested();
        table.EndLoadData();
        return (fetchedRows, hasMoreRows);
    }
}

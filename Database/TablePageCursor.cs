using System.Data;
using System.Data.Common;

namespace Oraclover;

internal sealed class TablePageCursor : IDisposable
{
    private readonly DbDataReader reader;
    private readonly DbCommand command;
    private readonly DbConnection connection;
    private readonly int pageSize;
    private bool bufferedRow;

    internal TablePageCursor(
        DbDataReader reader, DbCommand command, DbConnection connection, int pageSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        this.reader = reader;
        this.command = command;
        this.connection = connection;
        this.pageSize = pageSize;
    }

    internal bool HasMoreRows { get; private set; } = true;

    internal async Task<DataTable> ReadPageAsync(CancellationToken cancellationToken)
    {
        if (!HasMoreRows) throw new InvalidOperationException("There are no more table rows.");
        DataTable table = new DataTable();
        try
        {
            for (int i = 0; i < reader.FieldCount; i++)
                table.Columns.Add(reader.GetName(i), reader.GetFieldType(i));

            object[] values = new object[reader.FieldCount];
            table.BeginLoadData();
            try
            {
                for (int count = 0; count < pageSize; count++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    bool hasRow = bufferedRow || await reader.ReadAsync(cancellationToken);
                    bufferedRow = false;
                    if (!hasRow)
                    {
                        HasMoreRows = false;
                        break;
                    }

                    reader.GetValues(values);
                    table.Rows.Add(values).AcceptChanges();
                }

                if (HasMoreRows)
                {
                    bufferedRow = await reader.ReadAsync(cancellationToken);
                    HasMoreRows = bufferedRow;
                }
                cancellationToken.ThrowIfCancellationRequested();
            }
            finally
            {
                table.EndLoadData();
            }
            return table;
        }
        catch
        {
            table.Dispose();
            throw;
        }
    }

    internal static void AppendPage(DataTable table, DataTable page)
    {
        int originalCount = table.Rows.Count;
        try
        {
            foreach (DataRow row in page.Rows) table.ImportRow(row);
        }
        catch
        {
            while (table.Rows.Count > originalCount)
                table.Rows.RemoveAt(table.Rows.Count - 1);
            throw;
        }
    }

    public void Dispose()
    {
        try
        {
            reader.Dispose();
        }
        finally
        {
            try { command.Dispose(); }
            finally { connection.Dispose(); }
        }
    }
}

using System.Data;

namespace Oraclover;

internal sealed class WorksheetResultReader
{
    private readonly IDataReader source;
    private readonly int pageSize;
    private bool bufferedRow;

    internal WorksheetResultReader(IDataReader source, int pageSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);
        this.source = source;
        this.pageSize = pageSize;
    }

    internal bool HasMoreRows { get; private set; } = true;

    internal DataTable ReadPage()
    {
        if (!HasMoreRows) throw new InvalidOperationException("There are no more result rows.");
        DataTable table = new DataTable();
        try
        {
            using PageReader page = new PageReader(this);
            table.Load(page);
            return table;
        }
        catch
        {
            table.Dispose();
            throw;
        }
    }

    internal static void AppendPage(DataTable results, DataTable page)
    {
        results.BeginLoadData();
        try
        {
            foreach (DataRow row in page.Rows) results.ImportRow(row);
        }
        finally
        {
            results.EndLoadData();
        }
    }

    private sealed class PageReader : IDataReader
    {
        private readonly WorksheetResultReader owner;
        private IDataReader Source => owner.source;
        private int rowsRead;
        private bool finished;

        internal PageReader(WorksheetResultReader owner) => this.owner = owner;

        public bool Read()
        {
            if (finished) return false;
            if (rowsRead == owner.pageSize)
            {
                owner.bufferedRow = Source.Read();
                owner.HasMoreRows = owner.bufferedRow;
                finished = true;
                return false;
            }

            bool hasRow;
            if (owner.bufferedRow)
            {
                owner.bufferedRow = false;
                hasRow = true;
            }
            else
            {
                hasRow = Source.Read();
            }

            if (!hasRow)
            {
                owner.HasMoreRows = false;
                finished = true;
                return false;
            }

            rowsRead++;
            return true;
        }

        // DataTable.Load owns this page facade, not the underlying cursor.
        public bool NextResult() => false;
        public void Close() { }
        public void Dispose() { }
        public int Depth => Source.Depth;
        public bool IsClosed => Source.IsClosed;
        public int RecordsAffected => Source.RecordsAffected;
        public int FieldCount => Source.FieldCount;
        public object this[int i] => Source[i];
        public object this[string name] => Source[name];
        public DataTable? GetSchemaTable() => Source.GetSchemaTable();
        public bool GetBoolean(int i) => Source.GetBoolean(i);
        public byte GetByte(int i) => Source.GetByte(i);
        public long GetBytes(int i, long fieldOffset, byte[]? buffer, int bufferOffset, int length) =>
            Source.GetBytes(i, fieldOffset, buffer, bufferOffset, length);
        public char GetChar(int i) => Source.GetChar(i);
        public long GetChars(int i, long fieldOffset, char[]? buffer, int bufferOffset, int length) =>
            Source.GetChars(i, fieldOffset, buffer, bufferOffset, length);
        public IDataReader GetData(int i) => Source.GetData(i);
        public string GetDataTypeName(int i) => Source.GetDataTypeName(i);
        public DateTime GetDateTime(int i) => Source.GetDateTime(i);
        public decimal GetDecimal(int i) => Source.GetDecimal(i);
        public double GetDouble(int i) => Source.GetDouble(i);
        public Type GetFieldType(int i) => Source.GetFieldType(i);
        public float GetFloat(int i) => Source.GetFloat(i);
        public Guid GetGuid(int i) => Source.GetGuid(i);
        public short GetInt16(int i) => Source.GetInt16(i);
        public int GetInt32(int i) => Source.GetInt32(i);
        public long GetInt64(int i) => Source.GetInt64(i);
        public string GetName(int i) => Source.GetName(i);
        public int GetOrdinal(string name) => Source.GetOrdinal(name);
        public string GetString(int i) => Source.GetString(i);
        public object GetValue(int i) => Source.GetValue(i);
        public int GetValues(object[] values) => Source.GetValues(values);
        public bool IsDBNull(int i) => Source.IsDBNull(i);
    }
}

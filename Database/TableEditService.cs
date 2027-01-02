using System.Data;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover;

internal static class TableEditService
{
    internal sealed record DeleteTarget(RowLocator Locator);

    internal static void UpdateRow(
        OracleConnection connection,
        OracleTransaction transaction,
        string tableName,
        IReadOnlyList<string> primaryKeyColumns,
        string? rowIdColumnName,
        DataRow row)
    {
        using OracleCommand? command = CreateUpdateCommand(
            tableName, primaryKeyColumns, rowIdColumnName, row);
        if (command == null) return;

        command.Connection = connection;
        command.Transaction = transaction;
        int affectedRows = command.ExecuteNonQuery();
        if (affectedRows == 0)
        {
            throw new InvalidOperationException(
                $"The row in {tableName} was changed or removed since it was loaded. " +
                "Refresh the table and review the changes before retrying.");
        }
        if (affectedRows != 1)
        {
            throw new InvalidOperationException(
                $"Expected to update one row in {tableName}, but the database reported {affectedRows}.");
        }
    }

    internal static OracleCommand? CreateUpdateCommand(
        string tableName,
        IReadOnlyList<string> primaryKeyColumns,
        string? rowIdColumnName,
        DataRow row)
    {
        List<string> setClauses = new List<string>();
        List<DataColumn> changedColumns = new List<DataColumn>();
        List<OracleParameter> parameters = new List<OracleParameter>();

        foreach (DataColumn column in row.Table.Columns)
        {
            if (column.ColumnName == rowIdColumnName)
            {
                continue;
            }

            if (row[column, DataRowVersion.Current].Equals(row[column, DataRowVersion.Original]))
            {
                continue;
            }

            string parameterName = $"value{parameters.Count}";
            setClauses.Add($"{OracleIdentifier.Quote(column.ColumnName)} = :{parameterName}");
            parameters.Add(new OracleParameter(parameterName, row[column, DataRowVersion.Current]));
            changedColumns.Add(column);
        }

        if (setClauses.Count == 0) return null;

        List<string> whereClauses = new List<string>();
        foreach (string keyColumn in primaryKeyColumns)
        {
            object originalValue = row[keyColumn, DataRowVersion.Original];
            string quotedColumn = OracleIdentifier.Quote(keyColumn);
            if (originalValue == DBNull.Value)
            {
                whereClauses.Add($"{quotedColumn} IS NULL");
            }
            else
            {
                string parameterName = $"key{parameters.Count}";
                whereClauses.Add($"{quotedColumn} = :{parameterName}");
                parameters.Add(new OracleParameter(parameterName, originalValue));
            }
        }

        if (primaryKeyColumns.Count == 0)
        {
            if (rowIdColumnName == null)
            {
                throw new InvalidOperationException(
                    $"Cannot safely identify a row in {tableName} without a primary key or ROWID.");
            }

            string parameterName = $"rowId{parameters.Count}";
            whereClauses.Add($"ROWIDTOCHAR(ROWID) = :{parameterName}");
            OracleParameter rowIdParameter =
                new OracleParameter(parameterName, OracleDbType.Varchar2);
            rowIdParameter.Value = row[rowIdColumnName, DataRowVersion.Original];
            parameters.Add(rowIdParameter);
        }

        foreach (DataColumn column in changedColumns)
        {
            object originalValue = row[column, DataRowVersion.Original];
            string quotedColumn = OracleIdentifier.Quote(column.ColumnName);
            if (originalValue == DBNull.Value)
            {
                whereClauses.Add($"{quotedColumn} IS NULL");
            }
            else
            {
                string parameterName = $"original{parameters.Count}";
                whereClauses.Add($"{quotedColumn} = :{parameterName}");
                parameters.Add(new OracleParameter(parameterName, originalValue));
            }
        }

        OracleCommand command = new OracleCommand(
            $"UPDATE {OracleIdentifier.Quote(tableName)} SET {string.Join(", ", setClauses)} " +
            $"WHERE {string.Join(" AND ", whereClauses)}");
        command.BindByName = true;
        command.Parameters.AddRange(parameters.ToArray());
        return command;
    }

    internal static void InsertRow(
        OracleConnection connection,
        OracleTransaction transaction,
        string tableName,
        DataRow row,
        string? rowIdColumnName)
    {
        List<string> columns = new List<string>();
        List<string> placeholders = new List<string>();
        List<OracleParameter> parameters = new List<OracleParameter>();

        foreach (DataColumn column in row.Table.Columns)
        {
            if (string.Equals(column.ColumnName, rowIdColumnName,
                StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            object value = row[column, DataRowVersion.Current];
            if (value == DBNull.Value) continue;

            string parameterName = $"value{parameters.Count}";
            columns.Add(OracleIdentifier.Quote(column.ColumnName));
            placeholders.Add($":{parameterName}");
            parameters.Add(new OracleParameter(parameterName, value));
        }

        if (columns.Count == 0)
        {
            throw new InvalidOperationException(
                $"Enter a value in at least one column before inserting into {tableName}.");
        }

        using OracleCommand command = new OracleCommand(
            $"INSERT INTO {OracleIdentifier.Quote(tableName)} " +
            $"({string.Join(", ", columns)}) VALUES " +
            $"({string.Join(", ", placeholders)})",
            connection);
        command.Transaction = transaction;
        command.BindByName = true;
        command.Parameters.AddRange(parameters.ToArray());

        if (command.ExecuteNonQuery() != 1)
        {
            throw new InvalidOperationException(
                $"Expected to insert one row into {tableName}.");
        }
    }

    internal static void EnsureDeleteSupported(
        string tableName, IReadOnlyDictionary<string, string> columnTypes)
    {
        if (columnTypes.Count == 0)
        {
            throw new InvalidOperationException(
                $"Cannot safely delete from {tableName}: column metadata is unavailable.");
        }

        foreach ((string column, string type) in columnTypes)
        {
            if (type is not ("NUMBER" or "FLOAT" or "BINARY_FLOAT" or "BINARY_DOUBLE" or
                "CHAR" or "VARCHAR2" or "DATE" or "RAW"))
            {
                throw new InvalidOperationException(
                    $"Cannot safely delete from {tableName}: column {column} has type {type}, " +
                    "which cannot currently be checked for concurrent changes.");
            }
        }
    }

    internal static DeleteTarget CreateDeleteTarget(
        string tableName,
        RowLocator rowLocator,
        DataRow row,
        IReadOnlyDictionary<string, string> columnTypes,
        string? rowIdColumnName)
    {
        EnsureDeleteSupported(tableName, columnTypes);
        List<string> clauses = new List<string>(rowLocator.WhereClauses);
        List<OracleParameter> parameters = new List<OracleParameter>(rowLocator.Parameters);
        HashSet<string> checkedColumns = new HashSet<string>(StringComparer.Ordinal);

        foreach (DataColumn column in row.Table.Columns)
        {
            if (column.ColumnName == rowIdColumnName) continue;
            if (!columnTypes.ContainsKey(column.ColumnName))
            {
                throw new InvalidOperationException(
                    $"Cannot safely delete from {tableName}: column metadata does not match the loaded row.");
            }

            checkedColumns.Add(column.ColumnName);
            object original = row[column, DataRowVersion.Original];
            string quotedColumn = OracleIdentifier.Quote(column.ColumnName);
            if (original == DBNull.Value)
            {
                clauses.Add($"{quotedColumn} IS NULL");
            }
            else
            {
                string parameterName = $"originalDelete{parameters.Count}";
                string columnType = columnTypes[column.ColumnName];
                if (columnType is "CHAR" or "VARCHAR2")
                {
                    if (original is not string text)
                    {
                        throw new InvalidOperationException(
                            $"Cannot safely delete from {tableName}: column {column.ColumnName} " +
                            "was not loaded as text.");
                    }

                    clauses.Add($"LENGTH({quotedColumn}) = LENGTH(:{parameterName})");
                    // Bound each RAW conversion below Oracle's SQL RAW size limit.
                    for (int offset = 1; offset <= text.Length; offset += 200)
                    {
                        string columnChunk = $"SUBSTR({quotedColumn}, {offset}, 200)";
                        string parameterChunk = $"SUBSTR(:{parameterName}, {offset}, 200)";
                        clauses.Add(
                            $"NVL(UTL_RAW.CAST_TO_RAW({columnChunk}), HEXTORAW('00')) = " +
                            $"NVL(UTL_RAW.CAST_TO_RAW({parameterChunk}), HEXTORAW('00'))");
                    }
                }
                else
                {
                    clauses.Add($"{quotedColumn} = :{parameterName}");
                }
                parameters.Add(new OracleParameter(parameterName, original));
            }
        }

        if (checkedColumns.Count != columnTypes.Count)
        {
            throw new InvalidOperationException(
                $"Cannot safely delete from {tableName}: column metadata does not match the loaded row.");
        }
        return new DeleteTarget(new RowLocator(clauses, parameters));
    }

    internal static void DeleteRow(
        OracleConnection connection,
        OracleTransaction transaction,
        string tableName,
        DeleteTarget target)
    {
        RowLocator locator = target.Locator;
        using OracleCommand command = new OracleCommand(
            $"DELETE FROM {OracleIdentifier.Quote(tableName)} " +
            $"WHERE {string.Join(" AND ", locator.WhereClauses)}",
            connection);
        command.Transaction = transaction;
        command.BindByName = true;
        command.Parameters.AddRange(locator.CloneParameters());

        int affectedRows = command.ExecuteNonQuery();
        if (affectedRows == 0)
        {
            throw new InvalidOperationException(
                $"The row in {tableName} was changed or removed since it was loaded. " +
                "Refresh the table and review the changes before retrying.");
        }
        if (affectedRows != 1)
        {
            throw new InvalidOperationException(
                $"Expected to delete one row from {tableName}, but the database reported {affectedRows}.");
        }
    }

    internal static void UpdateBlob(
        OracleConnection connection,
        OracleTransaction transaction,
        string tableName,
        string columnName,
        RowLocator locator,
        byte[] bytes,
        byte[]? originalBytes)
    {
        using OracleCommand command = CreateBlobUpdateCommand(
            tableName, columnName, locator, bytes, originalBytes);
        command.Connection = connection;
        command.Transaction = transaction;

        int affectedRows = command.ExecuteNonQuery();
        if (affectedRows == 0)
        {
            throw new InvalidOperationException(
                $"The BLOB in {tableName}.{columnName} was changed or the row was removed " +
                "since it was opened. Refresh the table and review the changes before retrying.");
        }
        if (affectedRows != 1)
        {
            throw new InvalidOperationException(
                $"Expected to update one row in {tableName}, but the database reported {affectedRows}.");
        }
    }

    internal static OracleCommand CreateBlobUpdateCommand(
        string tableName,
        string columnName,
        RowLocator locator,
        byte[] bytes,
        byte[]? originalBytes)
    {
        string quotedColumn = OracleIdentifier.Quote(columnName);
        string originalCondition = originalBytes == null
            ? $"{quotedColumn} IS NULL"
            : originalBytes.Length == 0
                ? $"{quotedColumn} IS NOT NULL AND DBMS_LOB.GETLENGTH({quotedColumn}) = 0"
                : $"DBMS_LOB.GETLENGTH({quotedColumn}) = :originalBlobLength AND " +
                    $"DBMS_LOB.COMPARE({quotedColumn}, :originalBlob) = 0";
        OracleCommand command = new OracleCommand(
            $"UPDATE {OracleIdentifier.Quote(tableName)} " +
            $"SET {quotedColumn} = :blobValue " +
            $"WHERE {string.Join(" AND ", locator.WhereClauses)} AND {originalCondition}");
        try
        {
            command.BindByName = true;
            command.Parameters.Add(
                new OracleParameter("blobValue", OracleDbType.Blob)
                {
                    Size = bytes.Length,
                    Value = bytes
                });
            command.Parameters.AddRange(locator.CloneParameters());
            if (originalBytes is { Length: > 0 })
            {
                command.Parameters.Add(
                    new OracleParameter("originalBlobLength", OracleDbType.Int64)
                    {
                        Value = originalBytes.LongLength
                    });
                command.Parameters.Add(
                    new OracleParameter("originalBlob", OracleDbType.Blob)
                    {
                        Size = originalBytes.Length,
                        Value = originalBytes
                    });
            }
            return command;
        }
        catch
        {
            command.Dispose();
            throw;
        }
    }
}

using System.Data;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover.Tests;

public sealed class OracleScratchDatabaseFactAttribute : FactAttribute
{
    public const string SchemaChangesVariable = "ORACLOVER_TEST_ALLOW_SCHEMA_CHANGES";

    public OracleScratchDatabaseFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(
            OracleDatabaseFactAttribute.ConnectionVariable)))
        {
            Skip = $"Set {OracleDatabaseFactAttribute.ConnectionVariable} to run Oracle tests.";
        }
        else if (!string.Equals(
            Environment.GetEnvironmentVariable(SchemaChangesVariable), "1",
            StringComparison.Ordinal))
        {
            Skip = $"Set {SchemaChangesVariable}=1 to allow scratch-table tests.";
        }
    }
}

public class OracleScratchTableTests
{
    [OracleScratchDatabaseFact]
    public async Task WorksheetAndBrowserChangesRespectCommitAndRollback()
    {
        string connectionString = Environment.GetEnvironmentVariable(
            OracleDatabaseFactAttribute.ConnectionVariable)!;
        string tableName = "ORCV_T_" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant();
        using OracleConnection observer = new OracleConnection(connectionString);
        observer.Open();
        bool created = false;
        WorksheetExecutor worksheet = new WorksheetExecutor(connectionString);

        try
        {
            try
            {
                using OracleCommand create = new OracleCommand(
                    $"CREATE TABLE {tableName} " +
                    "(ID NUMBER(10) PRIMARY KEY, LABEL VARCHAR2(100) DEFAULT 'default', " +
                    "PAYLOAD BLOB)", observer);
                create.ExecuteNonQuery();
                created = true;
            }
            catch (OracleException ex)
            {
                throw new InvalidOperationException(
                    $"Scratch table creation was not confirmed. If the connection was lost, " +
                    $"check whether {tableName} needs cleanup.", ex);
            }

            Assert.Equal(1, ExecuteDml(worksheet,
                $"INSERT INTO {tableName} (ID, LABEL) VALUES (1, 'alpha')"));
            Assert.Equal(1, WorksheetCount(worksheet, tableName));
            Assert.Equal(0, ObserverCount(observer, tableName));
            FinishWorksheetTransaction(worksheet, commit: false);
            Assert.Equal(0, ObserverCount(observer, tableName));

            Assert.Equal(1, ExecuteDml(worksheet,
                $"INSERT INTO {tableName} (ID, LABEL) VALUES (1, 'alpha')"));
            FinishWorksheetTransaction(worksheet, commit: true);
            Assert.Equal(1, ObserverCount(observer, tableName));

            using DataTable staged = new DataTable();
            staged.Columns.Add("ID", typeof(int));
            staged.Columns.Add("LABEL", typeof(string));
            DataRow modified = staged.Rows.Add(1, "alpha");
            staged.AcceptChanges();
            modified["LABEL"] = "beta";
            DataRow inserted = staged.Rows.Add(2, "gamma");

            ApplyBrowserChanges(connectionString, tableName, modified, inserted, commit: false);
            Assert.Equal(1, ObserverCount(observer, tableName));
            Assert.Equal("alpha", ObserverLabel(observer, tableName, 1));

            ApplyBrowserChanges(connectionString, tableName, modified, inserted, commit: true);
            Assert.Equal(2, ObserverCount(observer, tableName));
            Assert.Equal("beta", ObserverLabel(observer, tableName, 1));
            Assert.Equal("gamma", ObserverLabel(observer, tableName, 2));

            DataRow defaulted = staged.Rows.Add(3, DBNull.Value);
            ApplyBrowserInsert(connectionString, tableName, defaulted);
            Assert.Equal("default", ObserverLabel(observer, tableName, 3));
            Assert.Equal(1, ExecuteDml(worksheet, $"DELETE FROM {tableName} WHERE ID = 3"));
            FinishWorksheetTransaction(worksheet, commit: true);

            byte[] blob = { 0, 42, 127, 128, 255 };
            ApplyBlobChange(connectionString, tableName, blob, commit: false);
            Assert.Null(ObserverBlobHex(observer, tableName));
            ApplyBlobChange(connectionString, tableName, blob, commit: true);
            Assert.Equal(Convert.ToHexString(blob), ObserverBlobHex(observer, tableName));

            Assert.Equal(1, ExecuteDml(worksheet, $"DELETE FROM {tableName} WHERE ID = 2"));
            Assert.Equal(1, WorksheetCount(worksheet, tableName));
            Assert.Equal(2, ObserverCount(observer, tableName));
            FinishWorksheetTransaction(worksheet, commit: false);
            Assert.Equal(2, ObserverCount(observer, tableName));

            Assert.Equal(1, ExecuteDml(worksheet, $"DELETE FROM {tableName} WHERE ID = 2"));
            FinishWorksheetTransaction(worksheet, commit: true);
            Assert.Equal(1, ObserverCount(observer, tableName));

            using OracleCommand select = new OracleCommand(
                $"SELECT ID, LABEL FROM {tableName} ORDER BY ID", observer);
            using var reader = await select.ExecuteReaderAsync();
            using DataTable loaded = new DataTable();
            var (fetchedRows, hasMoreRows) = await DatabaseBrowserForm.ReadTableRowsAsync(
                reader, loaded, loadAllRows: false, CancellationToken.None);
            Assert.Equal(1, fetchedRows);
            Assert.False(hasMoreRows);
            Assert.Equal("beta", loaded.Rows[0]["LABEL"]);
            Assert.Equal(DataRowState.Unchanged, loaded.Rows[0].RowState);

            VerifyMissingRowSafeguards(connectionString, tableName);
            Assert.Equal(1, ObserverCount(observer, tableName));
            ApplyBrowserDelete(connectionString, tableName, commit: false);
            Assert.Equal(1, ObserverCount(observer, tableName));
            ApplyBrowserDelete(connectionString, tableName, commit: true);
            Assert.Equal(0, ObserverCount(observer, tableName));
        }
        finally
        {
            try
            {
                if (worksheet.PendingTransaction != null)
                {
                    FinishWorksheetTransaction(worksheet, commit: false);
                }
            }
            finally
            {
                if (created)
                {
                    try
                    {
                        using OracleCommand drop = new OracleCommand(
                            $"DROP TABLE {tableName} PURGE", observer);
                        drop.ExecuteNonQuery();
                        using OracleCommand verify = new OracleCommand(
                            "SELECT COUNT(*) FROM USER_TABLES WHERE TABLE_NAME = :table_name",
                            observer);
                        verify.BindByName = true;
                        verify.Parameters.Add("table_name", OracleDbType.Varchar2).Value = tableName;
                        if (Convert.ToInt32(verify.ExecuteScalar()) != 0)
                        {
                            throw new InvalidOperationException("The scratch table still exists.");
                        }
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException(
                            $"Could not verify removal of scratch table {tableName}; " +
                            "manual cleanup may be required.", ex);
                    }
                }
            }
        }
    }

    private static int ExecuteDml(WorksheetExecutor worksheet, string statement)
    {
        var (results, affected) = worksheet.ExecuteStatement(
            statement, SqlStatementParser.Classify(statement));
        Assert.Null(results);
        Assert.NotNull(worksheet.PendingTransaction);
        return affected;
    }

    private static int WorksheetCount(WorksheetExecutor worksheet, string tableName)
    {
        string statement = $"SELECT COUNT(*) AS ROW_COUNT FROM {tableName}";
        var (results, _) = worksheet.ExecuteStatement(
            statement, SqlStatementParser.Classify(statement));
        using (results)
        {
            Assert.NotNull(results);
            return Convert.ToInt32(results.Rows[0]["ROW_COUNT"]);
        }
    }

    private static int ObserverCount(OracleConnection observer, string tableName)
    {
        using OracleCommand command = new OracleCommand(
            $"SELECT COUNT(*) FROM {tableName}", observer);
        return Convert.ToInt32(command.ExecuteScalar());
    }

    private static string ObserverLabel(OracleConnection observer, string tableName, int id)
    {
        using OracleCommand command = new OracleCommand(
            $"SELECT LABEL FROM {tableName} WHERE ID = :id", observer);
        command.BindByName = true;
        command.Parameters.Add("id", OracleDbType.Int32).Value = id;
        return Convert.ToString(command.ExecuteScalar())!;
    }

    private static void ApplyBrowserChanges(
        string connectionString, string tableName, DataRow modified, DataRow inserted, bool commit)
    {
        using OracleConnection connection = new OracleConnection(connectionString);
        connection.Open();
        using OracleTransaction transaction = connection.BeginTransaction();
        DatabaseBrowserForm.UpdateRow(
            connection, transaction, tableName, new[] { "ID" }, null, modified);
        DatabaseBrowserForm.InsertRow(connection, transaction, tableName, inserted, null);
        if (commit) transaction.Commit();
        else transaction.Rollback();
    }

    private static void ApplyBlobChange(
        string connectionString, string tableName, byte[] bytes, bool commit)
    {
        using OracleConnection connection = new OracleConnection(connectionString);
        connection.Open();
        using OracleTransaction transaction = connection.BeginTransaction();
        DatabaseBrowserForm.UpdateBlob(
            connection, transaction, tableName, "PAYLOAD", CreateLocator(1), bytes);
        Assert.Equal(Convert.ToHexString(bytes), ObserverBlobHex(connection, tableName));
        if (commit) transaction.Commit();
        else transaction.Rollback();
    }

    private static void ApplyBrowserInsert(
        string connectionString, string tableName, DataRow row)
    {
        using OracleConnection connection = new OracleConnection(connectionString);
        connection.Open();
        using OracleTransaction transaction = connection.BeginTransaction();
        DatabaseBrowserForm.InsertRow(connection, transaction, tableName, row, null);
        transaction.Commit();
    }

    private static void VerifyMissingRowSafeguards(string connectionString, string tableName)
    {
        using OracleConnection connection = new OracleConnection(connectionString);
        connection.Open();
        using OracleTransaction transaction = connection.BeginTransaction();
        using DataTable stale = new DataTable();
        stale.Columns.Add("ID", typeof(int));
        stale.Columns.Add("LABEL", typeof(string));
        DataRow missing = stale.Rows.Add(999, "before");
        stale.AcceptChanges();
        missing["LABEL"] = "after";

        Assert.Throws<InvalidOperationException>(() => DatabaseBrowserForm.UpdateRow(
            connection, transaction, tableName, new[] { "ID" }, null, missing));
        Assert.Throws<InvalidOperationException>(() => DatabaseBrowserForm.DeleteRow(
            connection, transaction, tableName, CreateLocator(999)));
        Assert.Throws<InvalidOperationException>(() => DatabaseBrowserForm.UpdateBlob(
            connection, transaction, tableName, "PAYLOAD", CreateLocator(999), new byte[] { 1 }));
        transaction.Rollback();
    }

    private static void ApplyBrowserDelete(string connectionString, string tableName, bool commit)
    {
        using OracleConnection connection = new OracleConnection(connectionString);
        connection.Open();
        using OracleTransaction transaction = connection.BeginTransaction();
        DatabaseBrowserForm.DeleteRow(connection, transaction, tableName, CreateLocator(1));
        if (commit) transaction.Commit();
        else transaction.Rollback();
    }

    private static DatabaseBrowserForm.RowLocator CreateLocator(int id)
    {
        return new DatabaseBrowserForm.RowLocator(
            new List<string> { "\"ID\" = :row_key" },
            new List<OracleParameter>
            {
                new OracleParameter("row_key", OracleDbType.Int32) { Value = id }
            });
    }

    private static string? ObserverBlobHex(OracleConnection connection, string tableName)
    {
        using OracleCommand command = new OracleCommand(
            $"SELECT RAWTOHEX(DBMS_LOB.SUBSTR(PAYLOAD, 100, 1)) FROM {tableName} WHERE ID = 1",
            connection);
        object? value = command.ExecuteScalar();
        return value == null || value == DBNull.Value ? null : Convert.ToString(value);
    }

    private static void FinishWorksheetTransaction(WorksheetExecutor worksheet, bool commit)
    {
        OracleTransaction transaction = worksheet.PendingTransaction
            ?? throw new InvalidOperationException("No worksheet transaction is pending.");
        OracleConnection? connection = worksheet.TransactionConnection;
        try
        {
            if (commit) transaction.Commit();
            else transaction.Rollback();
        }
        finally
        {
            worksheet.ClearTransaction();
            try { transaction.Dispose(); }
            finally { connection?.Dispose(); }
        }
    }
}

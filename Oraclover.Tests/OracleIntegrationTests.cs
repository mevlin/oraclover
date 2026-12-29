using System.Data;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover.Tests;

public sealed class OracleDatabaseFactAttribute : FactAttribute
{
    public const string ConnectionVariable = "ORACLOVER_TEST_CONNECTION_STRING";

    public OracleDatabaseFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable)))
        {
            Skip = $"Set {ConnectionVariable} to run read-only Oracle integration tests.";
        }
    }
}

public class OracleIntegrationTests
{
    [OracleDatabaseFact]
    public void CurrentUserSessionsHaveValidSessionIdentities()
    {
        string connectionString = Environment.GetEnvironmentVariable(
            OracleDatabaseFactAttribute.ConnectionVariable)!;
        using OracleConnection connection = new OracleConnection(connectionString);
        connection.Open();
        using OracleCommand command = new OracleCommand(BlockingSessionsService.CurrentUserSessionsQuery, connection);
        using OracleDataReader reader = command.ExecuteReader();
        using DataTable results = new DataTable();
        results.Load(reader);
        Assert.NotEmpty(results.Rows.Cast<DataRow>());
        Assert.All(results.Rows.Cast<DataRow>(), row =>
            Assert.True(OracleSessionIdentity.TryCreate(row["INSTANCE_ID"], row["SID"], row["SERIAL#"], out _)));
    }

    [OracleDatabaseFact]
    public void BlockingSessionQueryReturnsExpectedColumns()
    {
        string connectionString = Environment.GetEnvironmentVariable(
            OracleDatabaseFactAttribute.ConnectionVariable)!;
        using OracleConnection connection = new OracleConnection(connectionString);
        connection.Open();
        using OracleCommand command = new OracleCommand(BlockingSessionsService.Query, connection);
        using OracleDataReader reader = command.ExecuteReader();
        using DataTable results = new DataTable();
        results.Load(reader);
        foreach (string column in new[] { "BLOCKING_INSTANCE", "BLOCKING_SID", "BLOCKING_SERIAL",
            "BLOCKING_SQL_ID", "BLOCKING_SQL_SOURCE", "BLOCKING_SQL" })
            Assert.True(results.Columns.Contains(column), $"Missing {column} column.");
        Assert.Equal(typeof(string), results.Columns["BLOCKING_SQL"]!.DataType);
    }

    [OracleDatabaseFact]
    public void InvalidObjectsCanBeLoadedReadOnly()
    {
        string connectionString = Environment.GetEnvironmentVariable(
            OracleDatabaseFactAttribute.ConnectionVariable)!;
        using DataTable results = InvalidObjectsService.Load(connectionString);
        foreach (string column in new[] { "OBJECT_NAME", "OBJECT_TYPE", "STATUS", "LINE", "POSITION", "ERROR_TEXT" })
            Assert.True(results.Columns.Contains(column), $"Missing {column} column.");
        Assert.All(results.Rows.Cast<DataRow>(), row => Assert.Equal("INVALID", row["STATUS"]));
    }

    [OracleDatabaseFact]
    public void WorksheetExecutesReadOnlyQueryWithoutStartingTransaction()
    {
        string connectionString = Environment.GetEnvironmentVariable(
            OracleDatabaseFactAttribute.ConnectionVariable)!;
        const string input = "SELECT 42 AS TEST_VALUE FROM DUAL;";
        string statement = SqlStatementParser.Normalize(input);
        SqlStatementKind kind = SqlStatementParser.Classify(statement);
        WorksheetExecutor executor = new WorksheetExecutor(connectionString);

        var (results, affected) = executor.ExecuteStatement(statement, kind);

        using (results)
        {
            Assert.NotNull(results);
            Assert.Single(results.Rows);
            Assert.Equal(42, Convert.ToInt32(results.Rows[0]["TEST_VALUE"]));
        }
        Assert.Equal(0, affected);
        Assert.Null(executor.PendingTransaction);
        Assert.Null(executor.TransactionConnection);
    }

    [OracleDatabaseFact]
    public void WorksheetReadsTextNullAndDateValues()
    {
        string connectionString = Environment.GetEnvironmentVariable(
            OracleDatabaseFactAttribute.ConnectionVariable)!;
        const string statement =
            "SELECT CAST('sample' AS VARCHAR2(10)) AS TEXT_VALUE, " +
            "CAST(NULL AS VARCHAR2(10)) AS NULL_VALUE, " +
            "DATE '2024-01-02' AS DATE_VALUE FROM DUAL";
        WorksheetExecutor executor = new WorksheetExecutor(connectionString);

        var (results, _) = executor.ExecuteStatement(
            statement, SqlStatementParser.Classify(statement));

        using (results)
        {
            Assert.NotNull(results);
            Assert.Single(results.Rows);
            Assert.Equal("sample", results.Rows[0]["TEXT_VALUE"]);
            Assert.Equal(DBNull.Value, results.Rows[0]["NULL_VALUE"]);
            Assert.Equal(new DateTime(2024, 1, 2), results.Rows[0]["DATE_VALUE"]);
        }
        Assert.Null(executor.PendingTransaction);
    }

    [OracleDatabaseFact]
    public async Task BrowserReaderHonorsRowLimitAndLoadAll()
    {
        string connectionString = Environment.GetEnvironmentVariable(
            OracleDatabaseFactAttribute.ConnectionVariable)!;
        using OracleConnection connection = new OracleConnection(connectionString);
        await connection.OpenAsync();

        foreach (var (rowCount, loadAll, expectedCount, expectedHasMore) in new[]
        {
            (500, false, 500, false),
            (501, false, 500, true),
            (501, true, 501, false)
        })
        {
            using OracleCommand command = new OracleCommand(
                "SELECT LEVEL AS TEST_VALUE FROM DUAL CONNECT BY LEVEL <= :row_count",
                connection);
            command.BindByName = true;
            command.Parameters.Add("row_count", OracleDbType.Int32).Value = rowCount;
            using var reader = await command.ExecuteReaderAsync();
            using DataTable table = new DataTable();

            var (fetchedRows, hasMoreRows) = await DatabaseBrowserForm.ReadTableRowsAsync(
                reader, table, loadAll, CancellationToken.None);

            Assert.Equal(rowCount, fetchedRows);
            Assert.Equal(expectedCount, table.Rows.Count);
            Assert.Equal(expectedHasMore, hasMoreRows);
            Assert.All(table.Rows.Cast<DataRow>(),
                row => Assert.Equal(DataRowState.Unchanged, row.RowState));
        }
    }

    [OracleDatabaseFact]
    public void WorksheetCanReadTableMetadataWithoutFetchingTableData()
    {
        string connectionString = Environment.GetEnvironmentVariable(
            OracleDatabaseFactAttribute.ConnectionVariable)!;
        const string statement = "SELECT COUNT(*) AS TABLE_COUNT FROM USER_TABLES";
        WorksheetExecutor executor = new WorksheetExecutor(connectionString);

        var (results, _) = executor.ExecuteStatement(
            statement, SqlStatementParser.Classify(statement));

        using (results)
        {
            Assert.NotNull(results);
            Assert.Single(results.Rows);
            Assert.True(Convert.ToDecimal(results.Rows[0]["TABLE_COUNT"]) >= 0);
        }
        Assert.Null(executor.PendingTransaction);
    }
}

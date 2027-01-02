using System.Data;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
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
    public void WorksheetReadsQueryResultsInPages()
    {
        string connectionString = Environment.GetEnvironmentVariable(
            OracleDatabaseFactAttribute.ConnectionVariable)!;
        WorksheetExecutor executor = new WorksheetExecutor(connectionString);
        try
        {
            var (first, _) = executor.ExecuteStatement(
                "SELECT LEVEL AS TEST_VALUE FROM DUAL CONNECT BY LEVEL <= 1001",
                SqlStatementKind.Query);
            using (first)
            {
                Assert.NotNull(first);
                Assert.Equal(500, first.Rows.Count);
                Assert.Equal(1, Convert.ToInt32(first.Rows[0]["TEST_VALUE"]));
                Assert.True(executor.HasMoreResultRows);
            }

            using (DataTable second = executor.ReadNextResults())
            {
                Assert.Equal(500, second.Rows.Count);
                Assert.Equal(501, Convert.ToInt32(second.Rows[0]["TEST_VALUE"]));
                Assert.True(executor.HasMoreResultRows);
            }

            using (DataTable last = executor.ReadNextResults())
            {
                Assert.Single(last.Rows);
                Assert.Equal(1001, Convert.ToInt32(last.Rows[0]["TEST_VALUE"]));
                Assert.False(executor.HasMoreResultRows);
            }
        }
        finally
        {
            executor.CloseResults();
        }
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

            var (fetchedRows, hasMoreRows) = await TableRowReader.ReadAsync(
                reader, table, loadAll ? null : 500, CancellationToken.None);

            Assert.Equal(rowCount, fetchedRows);
            Assert.Equal(expectedCount, table.Rows.Count);
            Assert.Equal(expectedHasMore, hasMoreRows);
            Assert.All(table.Rows.Cast<DataRow>(),
                row => Assert.Equal(DataRowState.Unchanged, row.RowState));
        }
    }

    [OracleDatabaseFact]
    public void MetadataPrefetchSkipsStaleTablesAndLoadsCurrentTabs()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                string connectionString = Environment.GetEnvironmentVariable(
                    OracleDatabaseFactAttribute.ConnectionVariable)!;
                using OracleConnection connection = new OracleConnection(connectionString);
                connection.Open();
                using OracleCommand selectTable = new OracleCommand(
                    "SELECT TABLE_NAME FROM USER_TABLES WHERE ROWNUM = 1", connection);
                if (selectTable.ExecuteScalar() is not string tableName) return;
                using OracleCommand countColumns = new OracleCommand(
                    "SELECT COUNT(*) FROM USER_TAB_COLUMNS WHERE TABLE_NAME = :tableName", connection);
                countColumns.BindByName = true;
                countColumns.Parameters.Add("tableName", OracleDbType.Varchar2).Value = tableName;
                int expectedColumns = Convert.ToInt32(countColumns.ExecuteScalar());

                using DatabaseBrowserForm browser = new DatabaseBrowserForm(
                    connectionString, false, "test", () => { }, () => { });
                browser.CreateControl();
                const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
                Type type = typeof(DatabaseBrowserForm);
                FieldInfo nameField = type.GetField("currentTableName", instance)!;
                FieldInfo versionField = type.GetField("metadataRequestVersion", instance)!;
                SemaphoreSlim gate = (SemaphoreSlim)type.GetField("metadataPrefetchLock", instance)!
                    .GetValue(browser)!;
                MethodInfo prefetch = type.GetMethod("PrefetchMetadataAsync", instance)!;
                gate.Wait();
                Task stale;
                Task current;
                try
                {
                    nameField.SetValue(browser, "ORC_MISSING_TABLE");
                    versionField.SetValue(browser, 1);
                    stale = (Task)prefetch.Invoke(browser, new object[] { 1 })!;
                    nameField.SetValue(browser, tableName);
                    versionField.SetValue(browser, 2);
                    current = (Task)prefetch.Invoke(browser, new object[] { 2 })!;
                }
                finally
                {
                    gate.Release();
                }

                var timer = System.Diagnostics.Stopwatch.StartNew();
                while ((!stale.IsCompleted || !current.IsCompleted) &&
                    timer.Elapsed < TimeSpan.FromSeconds(90))
                {
                    Application.DoEvents();
                    Thread.Sleep(10);
                }
                Assert.True(stale.IsCompleted && current.IsCompleted, "Metadata prefetch timed out.");
                stale.GetAwaiter().GetResult();
                current.GetAwaiter().GetResult();
                var loaded = (HashSet<string>)type.GetField("loadedMetadata", instance)!
                    .GetValue(browser)!;
                Assert.Contains("tabColumns", loaded);
                Assert.Contains("tabConstraints", loaded);
                Assert.Contains("tabTriggers", loaded);
                foreach (string field in new[] { "gridColumns", "gridConstraints", "gridTriggers" })
                {
                    DataGridView grid = (DataGridView)type.GetField(field, instance)!.GetValue(browser)!;
                    DataTable data = Assert.IsType<DataTable>(grid.DataSource);
                    if (field == "gridColumns") Assert.Equal(expectedColumns, data.Rows.Count);
                    TabPage tab = (TabPage)grid.Parent!;
                    ((TabControl)tab.Parent!).SelectedTab = tab;
                    Assert.Same(data, grid.DataSource);
                }
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(120)), "Metadata prefetch test timed out.");
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [OracleDatabaseFact]
    public void ConstraintMetadataMatchesOriginalQueryAndResolvesMissingLocalReferences()
    {
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                string connectionString = Environment.GetEnvironmentVariable(
                    OracleDatabaseFactAttribute.ConnectionVariable)!;
                using OracleConnection connection = new OracleConnection(connectionString);
                connection.Open();
                using DatabaseBrowserForm browser = DatabaseBrowserForm.CreateDemo(() => { }, () => { });
                const BindingFlags instance = BindingFlags.NonPublic | BindingFlags.Instance;
                TabPage constraints = (TabPage)typeof(DatabaseBrowserForm)
                    .GetField("tabConstraints", instance)!.GetValue(browser)!;
                var request = ((DataGridView Grid, string Query))typeof(DatabaseBrowserForm)
                    .GetMethod("GetMetadataRequest", instance)!.Invoke(browser, new object[] { constraints })!;
                MethodInfo load = typeof(DatabaseBrowserForm).GetMethod(
                    "LoadMetadataTable", BindingFlags.NonPublic | BindingFlags.Static)!;

                using OracleCommand selectTable = new OracleCommand(
                    "SELECT TABLE_NAME FROM (SELECT TABLE_NAME FROM USER_CONSTRAINTS " +
                    "WHERE CONSTRAINT_TYPE = 'R' GROUP BY TABLE_NAME ORDER BY COUNT(*) DESC) " +
                    "WHERE ROWNUM = 1", connection);
                string tableName = selectTable.ExecuteScalar() as string ?? "ORC_MISSING_TABLE";
                const string originalQuery =
                    "SELECT c.CONSTRAINT_NAME, " +
                    "CASE c.CONSTRAINT_TYPE WHEN 'P' THEN 'PRIMARY KEY' " +
                    "WHEN 'U' THEN 'UNIQUE' WHEN 'R' THEN 'FOREIGN KEY' " +
                    "WHEN 'C' THEN 'CHECK' ELSE c.CONSTRAINT_TYPE END AS CONSTRAINT_TYPE, " +
                    "c.STATUS, c.VALIDATED, cc.COLUMN_NAME, cc.POSITION, " +
                    "r.OWNER AS REFERENCED_OWNER, r.TABLE_NAME AS REFERENCED_TABLE " +
                    "FROM USER_CONSTRAINTS c " +
                    "LEFT JOIN USER_CONS_COLUMNS cc ON cc.CONSTRAINT_NAME = c.CONSTRAINT_NAME " +
                    "AND cc.TABLE_NAME = c.TABLE_NAME " +
                    "LEFT JOIN ALL_CONSTRAINTS r ON r.OWNER = c.R_OWNER " +
                    "AND r.CONSTRAINT_NAME = c.R_CONSTRAINT_NAME " +
                    "WHERE c.TABLE_NAME = :tableName ORDER BY c.CONSTRAINT_NAME, cc.POSITION";
                foreach (string name in new[] { tableName, "ORC_MISSING_TABLE" })
                {
                    using OracleCommand command = new OracleCommand(originalQuery, connection);
                    command.BindByName = true;
                    command.Parameters.Add("tableName", OracleDbType.Varchar2).Value = name;
                    using OracleDataAdapter adapter = new OracleDataAdapter(command);
                    using DataTable expected = new DataTable();
                    adapter.Fill(expected);
                    using DataTable actual = (DataTable)load.Invoke(
                        null, new object[] { connection, name, request.Query, true })!;
                    Assert.Equal(expected.Columns.Cast<DataColumn>().Select(column => column.ColumnName),
                        actual.Columns.Cast<DataColumn>().Select(column => column.ColumnName));
                    Assert.Equal(expected.Rows.Count, actual.Rows.Count);
                    for (int i = 0; i < expected.Rows.Count; i++)
                        Assert.Equal(expected.Rows[i].ItemArray, actual.Rows[i].ItemArray);
                }

                using OracleCommand selectReference = new OracleCommand(
                    "SELECT OWNER, CONSTRAINT_NAME, TABLE_NAME FROM USER_CONSTRAINTS WHERE ROWNUM = 1",
                    connection);
                using OracleDataReader reader = selectReference.ExecuteReader();
                if (reader.Read())
                {
                    string owner = reader.GetString(0);
                    string name = reader.GetString(1);
                    string referencedTable = reader.GetString(2);
                    reader.Close();
                    using DataTable unresolved = new DataTable();
                    foreach (string column in new[] { "REFERENCED_OWNER", "REFERENCED_TABLE",
                        "INTERNAL_REF_OWNER", "INTERNAL_REF_NAME" })
                        unresolved.Columns.Add(column, typeof(string));
                    unresolved.Rows.Add(DBNull.Value, DBNull.Value, owner, name);
                    unresolved.Rows.Add(DBNull.Value, DBNull.Value, owner, name);
                    unresolved.Rows.Add(DBNull.Value, DBNull.Value, owner, "ORC_MISSING_CONSTRAINT");
                    typeof(DatabaseBrowserForm).GetMethod(
                        "ResolveConstraintReferences", BindingFlags.NonPublic | BindingFlags.Static)!
                        .Invoke(null, new object[] { connection, unresolved });
                    Assert.Equal(owner, unresolved.Rows[0]["REFERENCED_OWNER"]);
                    Assert.Equal(referencedTable, unresolved.Rows[0]["REFERENCED_TABLE"]);
                    Assert.Equal(unresolved.Rows[0].ItemArray, unresolved.Rows[1].ItemArray);
                    Assert.Equal(DBNull.Value, unresolved.Rows[2]["REFERENCED_OWNER"]);
                    Assert.Equal(DBNull.Value, unresolved.Rows[2]["REFERENCED_TABLE"]);
                    Assert.Equal(2, unresolved.Columns.Count);
                }
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(120)), "Constraint metadata test timed out.");
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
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

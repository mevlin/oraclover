using System.Data;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover.Tests;

public class OracleTablePageTests
{
    [OracleScratchDatabaseFact]
    public async Task PagesContinueTheOriginalSnapshotAcrossConcurrentChanges()
    {
        string connectionString = Environment.GetEnvironmentVariable(
            OracleDatabaseFactAttribute.ConnectionVariable)!;
        string table = "ORCV_P_" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant();
        using OracleConnection observer = new OracleConnection(connectionString);
        await observer.OpenAsync();
        bool created = false;
        try
        {
            try
            {
                using OracleCommand create = new OracleCommand(
                    $"CREATE TABLE {table} (ID NUMBER PRIMARY KEY, LABEL VARCHAR2(20))", observer);
                create.ExecuteNonQuery();
                created = true;
            }
            catch (OracleException ex)
            {
                throw new InvalidOperationException(
                    $"Scratch table creation was not confirmed. If the connection was lost, " +
                    $"check whether {table} needs cleanup.", ex);
            }

            using (OracleTransaction transaction = observer.BeginTransaction())
            {
                using OracleCommand insert = new OracleCommand(
                    $"INSERT INTO {table} SELECT LEVEL, 'before' FROM DUAL CONNECT BY LEVEL <= 1001",
                    observer);
                insert.Transaction = transaction;
                Assert.Equal(1001, insert.ExecuteNonQuery());
                transaction.Commit();
            }

            using OracleConnection connection = new OracleConnection(connectionString);
            await connection.OpenAsync();
            using OracleCommand command = new OracleCommand(
                $"SELECT ID, LABEL FROM {table} ORDER BY ID", connection);
            using var reader = await command.ExecuteReaderAsync();
            using TablePageCursor cursor = new TablePageCursor(reader, command, connection, 500);
            using DataTable first = await cursor.ReadPageAsync(CancellationToken.None);
            Assert.Equal(500, first.Rows.Count);
            Assert.True(cursor.HasMoreRows);

            using (OracleTransaction transaction = observer.BeginTransaction())
            {
                using OracleCommand update = new OracleCommand(
                    $"UPDATE {table} SET LABEL = 'after' WHERE ID = 750", observer);
                update.Transaction = transaction;
                Assert.Equal(1, update.ExecuteNonQuery());
                transaction.Commit();
            }

            using DataTable second = await cursor.ReadPageAsync(CancellationToken.None);
            Assert.Equal(500, second.Rows.Count);
            Assert.Equal("before", second.Rows[249]["LABEL"]);
            Assert.True(cursor.HasMoreRows);
            using DataTable third = await cursor.ReadPageAsync(CancellationToken.None);
            Assert.Single(third.Rows.Cast<DataRow>());
            Assert.Equal(1001m, third.Rows[0]["ID"]);
            Assert.False(cursor.HasMoreRows);
        }
        finally
        {
            if (created)
            {
                try
                {
                    using OracleCommand drop = new OracleCommand($"DROP TABLE {table} PURGE", observer);
                    drop.ExecuteNonQuery();
                    using OracleCommand verify = new OracleCommand(
                        "SELECT COUNT(*) FROM USER_TABLES WHERE TABLE_NAME = :name", observer);
                    verify.BindByName = true;
                    verify.Parameters.Add("name", OracleDbType.Varchar2).Value = table;
                    if (Convert.ToInt32(verify.ExecuteScalar()) != 0)
                        throw new InvalidOperationException("The scratch table still exists.");
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException(
                        $"Could not verify removal of scratch table {table}; manual cleanup may be required.", ex);
                }
            }
        }
    }
}

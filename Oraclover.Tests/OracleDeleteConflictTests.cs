using System.Data;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover.Tests;

public class OracleDeleteConflictTests
{
    [OracleScratchDatabaseFact]
    public void DeleteRejectsChangedScalarValuesAndPreservesTransactions()
    {
        string connectionString = Environment.GetEnvironmentVariable(
            OracleDatabaseFactAttribute.ConnectionVariable)!;
        string table = "ORCV_D_" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant();
        using OracleConnection browser = new OracleConnection(connectionString);
        using OracleConnection external = new OracleConnection(connectionString);
        browser.Open();
        external.Open();
        using (OracleCommand settings = new OracleCommand(
            "ALTER SESSION SET NLS_COMP = LINGUISTIC", browser))
            settings.ExecuteNonQuery();
        using (OracleCommand settings = new OracleCommand(
            "ALTER SESSION SET NLS_SORT = BINARY_CI", browser))
            settings.ExecuteNonQuery();
        bool created = false;
        try
        {
            try
            {
                using OracleCommand create = new OracleCommand(
                    $"CREATE TABLE {table} (ID NUMBER PRIMARY KEY, LABEL VARCHAR2(100), " +
                    "AMOUNT NUMBER, PAYLOAD RAW(20), FIXED CHAR(8), LONG_LABEL VARCHAR2(4000), " +
                    "EVENT_DATE DATE, REAL_NO BINARY_FLOAT, DOUBLE_NO BINARY_DOUBLE, FLOAT_NO FLOAT)", browser);
                create.ExecuteNonQuery();
                created = true;
            }
            catch (OracleException ex)
            {
                throw new InvalidOperationException(
                    $"Scratch table creation was not confirmed. If the connection was lost, " +
                    $"check whether {table} needs cleanup.", ex);
            }

            using (OracleTransaction transaction = external.BeginTransaction())
            {
                using OracleCommand insert = new OracleCommand(
                    $"INSERT INTO {table} (ID, LABEL, AMOUNT, PAYLOAD, FIXED, LONG_LABEL, " +
                    "EVENT_DATE, REAL_NO, DOUBLE_NO, FLOAT_NO) VALUES " +
                    "(1, 'before', NULL, HEXTORAW('0102'), 'text', RPAD('x', 3500, 'x'), " +
                    "DATE '2020-01-02', 1.5, 2.5, 3.5)", external);
                insert.Transaction = transaction;
                Assert.Equal(1, insert.ExecuteNonQuery());
                transaction.Commit();
            }

            using DataTable snapshot = new DataTable();
            using (OracleCommand select = new OracleCommand(
                $"SELECT ID, LABEL, AMOUNT, PAYLOAD, FIXED, LONG_LABEL, EVENT_DATE, REAL_NO, " +
                $"DOUBLE_NO, FLOAT_NO FROM {table} WHERE ID = 1", browser))
            using (OracleDataReader reader = select.ExecuteReader())
            {
                snapshot.Load(reader);
            }
            DataRow row = Assert.Single(snapshot.Rows.Cast<DataRow>());
            RowLocator key = new RowLocator(
                new List<string> { "\"ID\" = :key0" },
                new List<OracleParameter> { new OracleParameter("key0", row["ID"]) });
            row.Delete();
            Dictionary<string, string> types = new Dictionary<string, string>
            {
                ["ID"] = "NUMBER",
                ["LABEL"] = "VARCHAR2",
                ["AMOUNT"] = "NUMBER",
                ["PAYLOAD"] = "RAW",
                ["FIXED"] = "CHAR",
                ["LONG_LABEL"] = "VARCHAR2",
                ["EVENT_DATE"] = "DATE",
                ["REAL_NO"] = "BINARY_FLOAT",
                ["DOUBLE_NO"] = "BINARY_DOUBLE",
                ["FLOAT_NO"] = "FLOAT"
            };
            TableEditService.DeleteTarget target = TableEditService.CreateDeleteTarget(
                table, key, row, types, null);

            foreach ((string change, string restore) in new[]
            {
                ("LABEL = 'changed'", "LABEL = 'before'"),
                ("LABEL = 'BEFORE'", "LABEL = 'before'"),
                ("LABEL = 'before '", "LABEL = 'before'"),
                ("LABEL = NULL", "LABEL = 'before'"),
                ("AMOUNT = 5", "AMOUNT = NULL"),
                ("PAYLOAD = HEXTORAW('0304')", "PAYLOAD = HEXTORAW('0102')"),
                ("FIXED = 'TEXT'", "FIXED = 'text'"),
                ("LONG_LABEL = RPAD('x', 3499, 'x') || 'y'", "LONG_LABEL = RPAD('x', 3500, 'x')"),
                ("EVENT_DATE = DATE '2020-01-03'", "EVENT_DATE = DATE '2020-01-02'"),
                ("REAL_NO = 1.75", "REAL_NO = 1.5"),
                ("DOUBLE_NO = 2.75", "DOUBLE_NO = 2.5"),
                ("FLOAT_NO = 3.75", "FLOAT_NO = 3.5")
            })
            {
                UpdateAndCommit(external, table, change);
                using (OracleTransaction transaction = browser.BeginTransaction())
                {
                    InvalidOperationException error = Assert.Throws<InvalidOperationException>(
                        () => TableEditService.DeleteRow(browser, transaction, table, target));
                    Assert.Contains("changed or removed", error.Message);
                    transaction.Rollback();
                }
                Assert.Equal(1, CountRows(external, table));
                UpdateAndCommit(external, table, restore);
            }

            using (OracleTransaction transaction = browser.BeginTransaction())
            {
                TableEditService.DeleteRow(browser, transaction, table, target);
                transaction.Rollback();
            }
            Assert.Equal(1, CountRows(external, table));
            using (OracleTransaction transaction = browser.BeginTransaction())
            {
                TableEditService.DeleteRow(browser, transaction, table, target);
                transaction.Commit();
            }
            Assert.Equal(0, CountRows(external, table));
            using (OracleTransaction transaction = browser.BeginTransaction())
            {
                Assert.Throws<InvalidOperationException>(
                    () => TableEditService.DeleteRow(browser, transaction, table, target));
                transaction.Rollback();
            }
        }
        finally
        {
            if (created)
            {
                try
                {
                    using OracleCommand drop = new OracleCommand($"DROP TABLE {table} PURGE", browser);
                    drop.ExecuteNonQuery();
                    using OracleCommand verify = new OracleCommand(
                        "SELECT COUNT(*) FROM USER_TABLES WHERE TABLE_NAME = :name", browser);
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

    private static void UpdateAndCommit(OracleConnection connection, string table, string values)
    {
        using OracleTransaction transaction = connection.BeginTransaction();
        using OracleCommand command = new OracleCommand(
            $"UPDATE {table} SET {values} WHERE ID = 1", connection);
        command.Transaction = transaction;
        Assert.Equal(1, command.ExecuteNonQuery());
        transaction.Commit();
    }

    private static int CountRows(OracleConnection connection, string table)
    {
        using OracleCommand command = new OracleCommand($"SELECT COUNT(*) FROM {table}", connection);
        return Convert.ToInt32(command.ExecuteScalar());
    }
}

using System.Data;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover;

internal sealed class WorksheetExecutor
{
    private readonly string connectionString;
    private OracleConnection? transactionConnection;
    private OracleTransaction? pendingTransaction;

    public WorksheetExecutor(string connectionString)
    {
        this.connectionString = connectionString;
    }

    public OracleConnection? TransactionConnection => transactionConnection;
    public OracleTransaction? PendingTransaction => pendingTransaction;

    public void ClearTransaction()
    {
        pendingTransaction = null;
        transactionConnection = null;
    }

    public (DataTable? Results, int Affected) ExecuteStatement(
        string statement, SqlStatementKind kind)
    {
        if (kind == SqlStatementKind.Query)
        {
            DataTable results = new DataTable();
            if (pendingTransaction != null && transactionConnection != null)
            {
                using OracleCommand command = new OracleCommand(statement, transactionConnection)
                {
                    Transaction = pendingTransaction
                };
                using OracleDataReader reader = command.ExecuteReader();
                results.Load(reader);
            }
            else
            {
                using OracleConnection connection = new OracleConnection(connectionString);
                connection.Open();
                using OracleCommand command = new OracleCommand(statement, connection);
                using OracleDataReader reader = command.ExecuteReader();
                results.Load(reader);
            }
            return (results, 0);
        }

        if (kind == SqlStatementKind.Dml)
        {
            if (pendingTransaction == null)
            {
                OracleConnection connection = new OracleConnection(connectionString);
                try
                {
                    connection.Open();
                    pendingTransaction = connection.BeginTransaction();
                    transactionConnection = connection;
                }
                catch
                {
                    connection.Dispose();
                    throw;
                }
            }

            using OracleCommand command = new OracleCommand(statement, transactionConnection)
            {
                Transaction = pendingTransaction
            };
            return (null, command.ExecuteNonQuery());
        }

        using OracleConnection ddlConnection = new OracleConnection(connectionString);
        ddlConnection.Open();
        using OracleCommand ddlCommand = new OracleCommand(statement, ddlConnection);
        return (null, ddlCommand.ExecuteNonQuery());
    }
}

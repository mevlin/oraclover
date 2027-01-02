using System.Data;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover;

internal sealed class WorksheetExecutor
{
    private const int ResultPageSize = 500;
    private readonly string connectionString;
    private OracleConnection? transactionConnection;
    private OracleTransaction? pendingTransaction;
    private OracleConnection? resultConnection;
    private OracleCommand? resultCommand;
    private OracleDataReader? resultReader;
    private WorksheetResultReader? resultPages;

    public WorksheetExecutor(string connectionString)
    {
        this.connectionString = connectionString;
    }

    public OracleConnection? TransactionConnection => transactionConnection;
    public OracleTransaction? PendingTransaction => pendingTransaction;
    public bool HasMoreResultRows => resultPages?.HasMoreRows == true;

    public void ClearTransaction()
    {
        pendingTransaction = null;
        transactionConnection = null;
    }

    public (DataTable? Results, int Affected) ExecuteStatement(
        string statement, SqlStatementKind kind)
    {
        CloseResults();
        if (kind == SqlStatementKind.Query)
        {
            try
            {
                OracleConnection connection;
                if (pendingTransaction != null && transactionConnection != null)
                {
                    connection = transactionConnection;
                }
                else
                {
                    resultConnection = new OracleConnection(connectionString);
                    resultConnection.Open();
                    connection = resultConnection;
                }

                resultCommand = new OracleCommand(statement, connection)
                {
                    Transaction = pendingTransaction
                };
                resultReader = resultCommand.ExecuteReader();
                resultPages = new WorksheetResultReader(resultReader, ResultPageSize);
                return (ReadNextResults(), 0);
            }
            catch (Exception ex)
            {
                CloseResultsAfterFailure(ex);
                throw;
            }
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

    public DataTable ReadNextResults()
    {
        WorksheetResultReader pages = resultPages
            ?? throw new InvalidOperationException("There are no more result rows.");
        DataTable? results = null;
        try
        {
            results = pages.ReadPage();
            if (!pages.HasMoreRows) CloseResults();
            return results;
        }
        catch (Exception ex)
        {
            results?.Dispose();
            CloseResultsAfterFailure(ex);
            throw;
        }
    }

    private void CloseResultsAfterFailure(Exception error)
    {
        try
        {
            CloseResults();
        }
        catch (Exception closeException)
        {
            throw new AggregateException("Reading and closing SQL results failed.", error, closeException);
        }
    }

    public void CloseResults()
    {
        OracleDataReader? reader = resultReader;
        OracleCommand? command = resultCommand;
        OracleConnection? connection = resultConnection;
        resultPages = null;
        resultReader = null;
        resultCommand = null;
        resultConnection = null;
        try
        {
            reader?.Dispose();
        }
        finally
        {
            try { command?.Dispose(); }
            finally { connection?.Dispose(); }
        }
    }
}

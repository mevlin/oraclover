using System;
using System.Data;
using System.Globalization;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover;

internal static class InvalidObjectsService
{
    private const string Query =
        "SELECT o.OBJECT_NAME, o.OBJECT_TYPE, o.STATUS, " +
        "e.LINE, e.POSITION, e.TEXT AS ERROR_TEXT " +
        "FROM USER_OBJECTS o " +
        "LEFT JOIN USER_ERRORS e ON e.NAME = o.OBJECT_NAME AND e.TYPE = o.OBJECT_TYPE " +
        "WHERE o.STATUS = 'INVALID' " +
        "ORDER BY o.OBJECT_TYPE, o.OBJECT_NAME, e.SEQUENCE";

    public static DataTable Load(string? connectionString)
    {
        if (connectionString == null) return DemoData.CreateDiagnostic("Invalid Objects");
        DataTable table = new DataTable();
        try
        {
            using OracleConnection connection = new OracleConnection(connectionString);
            connection.Open();
            using OracleCommand command = new OracleCommand(Query, connection);
            using OracleDataReader reader = command.ExecuteReader();
            table.Load(reader);
            return table;
        }
        catch
        {
            table.Dispose();
            throw;
        }
    }

    public static int RecompileAll(string connectionString)
    {
        using OracleConnection connection = new OracleConnection(connectionString);
        connection.Open();
        using OracleCommand compile = new OracleCommand(
            "BEGIN DBMS_UTILITY.COMPILE_SCHEMA(" +
            "schema => USER, compile_all => FALSE, reuse_settings => TRUE); END;", connection)
        {
            CommandTimeout = 0
        };
        compile.ExecuteNonQuery();
        using OracleCommand count = new OracleCommand(
            "SELECT COUNT(*) FROM USER_OBJECTS WHERE STATUS = 'INVALID'", connection);
        return Convert.ToInt32(count.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    public static void RecompileOne(string connectionString, string objectName, string objectType)
    {
        string sql = BuildCompileStatement(objectName, objectType);
        using OracleConnection connection = new OracleConnection(connectionString);
        connection.Open();
        using OracleCommand command = new OracleCommand(sql, connection) { CommandTimeout = 0 };
        command.ExecuteNonQuery();
    }

    internal static string BuildCompileStatement(string objectName, string objectType)
    {
        if (string.IsNullOrEmpty(objectName))
            throw new InvalidOperationException("The selected object has no name.");
        (string type, string suffix) = objectType switch
        {
            "PROCEDURE" => ("PROCEDURE", ""),
            "FUNCTION" => ("FUNCTION", ""),
            "PACKAGE" => ("PACKAGE", " SPECIFICATION"),
            "PACKAGE BODY" => ("PACKAGE", " BODY"),
            "TRIGGER" => ("TRIGGER", ""),
            "TYPE" => ("TYPE", " SPECIFICATION"),
            "TYPE BODY" => ("TYPE", " BODY"),
            "VIEW" => ("VIEW", ""),
            "MATERIALIZED VIEW" => ("MATERIALIZED VIEW", ""),
            "SYNONYM" => ("SYNONYM", ""),
            "LIBRARY" => ("LIBRARY", ""),
            _ => throw new InvalidOperationException(
                $"Recompiling a single object of type '{objectType}' is not supported.")
        };
        string name = OracleIdentifier.Quote(objectName);
        string reuse = type is "VIEW" or "MATERIALIZED VIEW" or "SYNONYM" ? "" : " REUSE SETTINGS";
        return $"ALTER {type} {name} COMPILE{suffix}{reuse}";
    }
}

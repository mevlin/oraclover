using System;
using System.Globalization;
using Oracle.ManagedDataAccess.Client;

namespace Oraclover;

internal readonly record struct OracleSessionIdentity(int Instance, int Sid, int Serial)
{
    internal static bool TryCreate(object? instance, object? sid, object? serial,
        out OracleSessionIdentity session)
    {
        static bool Parse(object? value, out int number) =>
            int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture),
                NumberStyles.None, CultureInfo.InvariantCulture, out number);

        if (Parse(instance, out int instanceNumber) && instanceNumber > 0 &&
            Parse(sid, out int sidNumber) && sidNumber >= 0 &&
            Parse(serial, out int serialNumber) && serialNumber >= 0)
        {
            session = new OracleSessionIdentity(instanceNumber, sidNumber, serialNumber);
            return true;
        }
        session = default;
        return false;
    }

    internal string KillCommand =>
        FormattableString.Invariant($"ALTER SYSTEM KILL SESSION '{Sid},{Serial},@{Instance}' IMMEDIATE");
}

internal static class BlockingSessionsService
{
    internal const string CurrentUserSessionsQuery =
        "SELECT TO_NUMBER(SYS_CONTEXT('USERENV', 'INSTANCE')) AS INSTANCE_ID, " +
        "SID, SERIAL#, USERNAME, STATUS, LOGON_TIME, MACHINE, " +
        "PROGRAM, SQL_ID, EVENT FROM V$SESSION " +
        "WHERE USERNAME = SYS_CONTEXT('USERENV', 'SESSION_USER') " +
        "ORDER BY LOGON_TIME DESC";

    internal const string Query =
        "SELECT w.INST_ID AS WAITING_INSTANCE, w.SID AS WAITING_SID, " +
        "w.SERIAL# AS WAITING_SERIAL, w.USERNAME AS WAITING_USER, " +
        "b.INST_ID AS BLOCKING_INSTANCE, b.SID AS BLOCKING_SID, " +
        "b.SERIAL# AS BLOCKING_SERIAL, b.USERNAME AS BLOCKING_USER, " +
        "w.EVENT, w.SECONDS_IN_WAIT, w.SQL_ID AS WAITING_SQL_ID, " +
        "NVL(b.SQL_ID, b.PREV_SQL_ID) AS BLOCKING_SQL_ID, " +
        "CASE WHEN b.SQL_ID IS NOT NULL THEN 'Current' " +
        "WHEN b.PREV_SQL_ID IS NOT NULL THEN 'Previous' END AS BLOCKING_SQL_SOURCE, " +
        "(SELECT s.SQL_FULLTEXT FROM GV$SQLAREA s " +
        "WHERE s.INST_ID = b.INST_ID AND s.SQL_ID = NVL(b.SQL_ID, b.PREV_SQL_ID) " +
        "AND ROWNUM = 1) AS BLOCKING_SQL " +
        "FROM GV$SESSION w " +
        "LEFT JOIN GV$SESSION b ON b.INST_ID = w.BLOCKING_INSTANCE AND b.SID = w.BLOCKING_SESSION " +
        "WHERE w.BLOCKING_SESSION_STATUS = 'VALID' " +
        "ORDER BY w.SECONDS_IN_WAIT DESC";

    internal static void Kill(string connectionString, OracleSessionIdentity session) =>
        KillChecked(connectionString, session,
            "AND EXISTS (SELECT 1 FROM GV$SESSION w WHERE " +
            "w.BLOCKING_SESSION_STATUS = 'VALID' AND w.BLOCKING_INSTANCE = b.INST_ID " +
            "AND w.BLOCKING_SESSION = b.SID)",
            "The selected session is no longer blocking, or its identity has changed. Refresh the list.");

    internal static void KillCurrentUserSession(string connectionString, OracleSessionIdentity session) =>
        KillChecked(connectionString, session,
            "AND b.USERNAME = SYS_CONTEXT('USERENV', 'SESSION_USER')",
            "The session no longer exists or no longer belongs to the connected user. Refresh the list.");

    private static void KillChecked(string connectionString, OracleSessionIdentity session,
        string additionalCondition, string staleMessage)
    {
        OracleConnectionStringBuilder builder = new OracleConnectionStringBuilder(connectionString)
        {
            Pooling = false
        };
        using OracleConnection connection = new OracleConnection(builder.ConnectionString);
        connection.Open();
        using OracleCommand check = connection.CreateCommand();
        check.BindByName = true;
        check.CommandText =
            "SELECT COUNT(*) FROM GV$SESSION b WHERE b.INST_ID = :instanceId " +
            "AND b.SID = :sid AND b.SERIAL# = :serial " + additionalCondition;
        check.Parameters.Add("instanceId", OracleDbType.Int32).Value = session.Instance;
        check.Parameters.Add("sid", OracleDbType.Int32).Value = session.Sid;
        check.Parameters.Add("serial", OracleDbType.Int32).Value = session.Serial;
        if (Convert.ToInt32(check.ExecuteScalar(), CultureInfo.InvariantCulture) == 0)
            throw new InvalidOperationException(staleMessage);

        using OracleCommand kill = connection.CreateCommand();
        kill.CommandText = session.KillCommand;
        kill.ExecuteNonQuery();
    }
}

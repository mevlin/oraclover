using Oracle.ManagedDataAccess.Client;

namespace Oraclover;

internal sealed record RowLocator(
    List<string> WhereClauses,
    List<OracleParameter> Parameters)
{
    internal OracleParameter[] CloneParameters()
    {
        OracleParameter[] copies = new OracleParameter[Parameters.Count];
        for (int i = 0; i < Parameters.Count; i++)
        {
            OracleParameter parameter = Parameters[i];
            copies[i] = new OracleParameter(
                parameter.ParameterName, parameter.OracleDbType)
            {
                Direction = parameter.Direction,
                Size = parameter.Size,
                Value = parameter.Value
            };
        }

        return copies;
    }
}

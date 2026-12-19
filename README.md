To build use:

<pre>
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
</pre>

The window title uses the Version tag in Oraclover.csproj (for example,
<b>Oraclover 26.8.0.1</b>). Each publish also creates a date-stamped executable
in ./releases/ using the format <b>Oraclover_YY.MM.DD.exe</b>, based on the
publish date.

## Oracle database compatibility

The client uses Oracle.ManagedDataAccess.Core 23.4.0. Treat Oracle Database 12c
Release 1 (12.1.0.2) or later as the minimum supported database version. The
current .NET 8 / ODP.NET Core setup does not support Oracle 10g or 11g.

The table listing uses `USER_TABLES` and ordinary `ORDER BY` syntax to avoid
newer SQL features, but SQL compatibility does not override the provider's
minimum database version. See Oracle's
[ODP.NET system requirements](https://docs.oracle.com/en/database/oracle/oracle-database/21/odpnt/InstallSystemRequirements.html).

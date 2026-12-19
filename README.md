To build use:

<pre>
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
</pre>

If the Version tag in Oraclover.csproj is 26.8.0.1:
+ the window title will be <b>Oraclover v26.8.0.1</b>
+ the file <b>Oraclover_v26.8.0.1.exe</b> will be created in ./releases/

## Oracle database compatibility

The client uses Oracle.ManagedDataAccess.Core 23.4.0. Treat Oracle Database 12c
Release 1 (12.1.0.2) or later as the minimum supported database version. The
current .NET 8 / ODP.NET Core setup does not support Oracle 10g or 11g.

The table listing uses `USER_TABLES` and ordinary `ORDER BY` syntax to avoid
newer SQL features, but SQL compatibility does not override the provider's
minimum database version. See Oracle's
[ODP.NET system requirements](https://docs.oracle.com/en/database/oracle/oracle-database/21/odpnt/InstallSystemRequirements.html).

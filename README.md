# Oraclover

Oraclover is a Windows desktop database browser for Oracle Database. It provides a straightforward interface for exploring a user's tables and objects, inspecting schemas, filtering data, running Oracle SQL, and diagnosing common database issues.

Built with C# and Windows Forms on .NET 10, with Oracle Managed Data Access (ODP.NET Core).

## Features

### Database browsing

- Browse all tables owned by the connected Oracle user.
- Search the table list and inspect table data.
- View table columns, constraints, triggers, indexes, and table details.
- Filter visible text columns with incremental text search.
- Apply a custom `WHERE` condition to the loaded table data.
- Refresh the current table while optionally preserving filters.
- Export the visible data to CSV.
- Open more than one browser window for the same connection.

### Data editing

- Stage cell edits directly in the data grid.
- Commit staged edits or roll them back.
- Tables with primary keys support editing with primary-key-based updates.
- Tables without primary keys can use an explicit ROWID-based editing mode.
- Before the application moves to another table or closes, it warns when staged edits have not been committed.

> Editing and transaction actions directly affect the database. Always verify the selected table and the intended changes before committing.

### SQL worksheet

- Run one Oracle SQL statement at a time.
- Query data with `SELECT` and `WITH` statements.
- Run DML such as `INSERT`, `UPDATE`, `DELETE`, and `MERGE`.
- Run DDL and return a warning before execution.
- Commit or roll back pending DML from the worksheet.
- Receive a warning if uncommitted DML is pending when the worksheet is closed.

Oracle commits DDL implicitly. DDL execution should therefore be used with care.

### Database objects

The read-only Database Objects browser lists objects owned by the current Oracle user and filters them by type.

It can display definitions for:

- Views
- Functions
- Procedures
- Packages
- Package bodies
- Triggers
- Types
- Type bodies

For other object types, the window shows metadata only.

### Diagnostics

The **Diagnostics** menu includes:

- SQL Worksheet
- Invalid Objects
- Blocking Sessions
- Current User Sessions

### Appearance and windows

- Choose a light or dark preset, or customize the application background, surfaces, text, accent, borders, and alternating grid rows.
- Change the interface font family and size, and see changes in the live preview before applying.
- Import and export reusable theme profile JSON files.
- The applied theme is saved locally and restored on the next launch.
- Open a separate browser window.
- Open and manage multiple SQL worksheets and object browsers.

Select **Theme...** on the login screen, or **Theme editor...** from the database browser menu. Adjust the settings and inspect the preview, then select **Apply theme** to use and save the profile. **Cancel** closes the editor without applying pending changes.

Use **Save profile...** to export the current editor settings to an `.oraclover-theme.json` file. Use **Import profile...** to load a previously exported profile into the editor; apply it to make it active. Profiles include the selected font family and size, so the font must also be installed on the computer where the profile is imported. The currently applied profile is stored in `%APPDATA%\Oraclover\theme.json`.

## Requirements

- Windows with the `.NET 10 Desktop Runtime` (x64 for the `win-x64` release)
- Oracle Managed Data Access for .NET, included as a project dependency
- Network access to an Oracle database
- Oracle database credentials with permission to access the required objects

Oracle Database 12c Release 1 (12.1.0.2) or later is the recommended minimum database version for this application. Oracle 10g and 11g are not supported.

## Getting started

### Run a release

1. Download the dated `Oraclover_YY.MM.DD[.build].exe` from the `releases` folder or the project's Releases section. The optional build suffix distinguishes multiple builds made on the same day.
2. Run the executable on Windows.
3. Enter the Oracle connection details:
   - Username
   - Password
   - Host name or IP address
   - Port, usually `1521`
   - Service name, such as `ORCL`
4. Keep **Require encrypted TCPS and server verification** enabled unless your Oracle listener and wallet/TLS setup have been configured for TCPS.
5. Select **Login**.

The login window validates the username, password, host, port, and service name before opening the database browser. If the required .NET 10 Desktop Runtime is missing, the Windows app host displays its runtime installation guidance before the application starts. Install the x64 Desktop Runtime from the [official .NET 10 download page](https://dotnet.microsoft.com/download/dotnet/10.0).

### Build and run from source

From a terminal in the project directory:

```powershell
dotnet restore
dotnet run
```

Requirements:

- .NET 10 SDK
- Windows Forms development support
- Oracle connectivity

### Publish a single-file executable

The project uses a framework-dependent, single-file publication for `win-x64`:

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=false
```

The project enables single-file compression, which is not supported for framework-dependent publishing. The command-line override disables compression for this publish.

The publish target creates:

- `bin/Release/net10.0-windows/win-x64/publish/Oraclover.exe`
- `releases/Oraclover_YY.MM.DD.exe`
- `releases/icon.ico`

The executable name and window title use the build version. The version is generated from the publish date as `yy.MM.dd`. For example, a build on December 19, 2026 produces version `26.12.19` and `Oraclover_26.12.19.exe`.

When publishing multiple builds on the same day, pass a unique version with a revision suffix (for example, `-p:Version=26.12.20.2`) to avoid overwriting the earlier dated executable.

## Connection security

TCPS is enabled by default in the login window. When TCPS is selected, the application constructs an Oracle TCPS connection with SSL server DN matching.

If TCPS is disabled, Oraclover warns that credentials and database traffic may be sent unencrypted. This option should only be used for a trusted network or a database listener that intentionally uses a non-TLS connection.

## Using the browser

1. Select a table from the table list.
2. Use the text filter to search text columns.
3. Use the **WHERE / ORDER BY** field to filter or sort the loaded rows, then select **Apply**.
4. Use **Refresh** to reload the table.
5. Use **Export CSV** to save the currently displayed rows.
6. Open **Columns**, **Constraints**, **Triggers**, **Indexes**, or **Details** to inspect table metadata.

If a table has a primary key, primary-key columns are bold and italic in the grid and are not editable. If a table has no primary key, editing is read-only by default. An optional ROWID mode enables editing when the Oracle row is identifiable by ROWID.

The **WHERE / ORDER BY** field works on the rows already loaded into the browser; it does not rerun a query on Oracle. Enter a row-filter expression alone, `ORDER BY TIME` to sort without adding a row filter, or combine them as `STATUS = 'OPEN' ORDER BY TIME DESC`. Sort by multiple columns with commas and optional `ASC` or `DESC` directions. The separate text-search filter remains active independently.

## SQL worksheet behavior

The worksheet accepts a single SQL statement and removes a trailing semicolon before execution.

Supported statement categories:

| Category | Examples | Transaction behavior |
|---|---|---|
| Query | `SELECT`, `WITH` | Results are shown in the grid |
| DML | `INSERT`, `UPDATE`, `DELETE`, `MERGE` | Pending until Commit or Rollback |
| DDL | `CREATE`, `ALTER`, `DROP`, `TRUNCATE`, and others | Oracle commits implicitly |
| Transaction control | `COMMIT`, `ROLLBACK` | Rejected; use the worksheet buttons instead |

The worksheet does not execute multiple statements or Oracle SQL scripts.

## Project structure

| File | Purpose |
|---|---|
| `Program.cs` | Application entry point and login flow |
| `LoginForm.cs` | Oracle connection input and validation |
| `DatabaseBrowserForm.cs` | Table browser, editing, filtering, and CSV export |
| `SqlWorksheetForm.cs` | SQL execution and transaction controls |
| `DatabaseObjectsForm.cs` | Read-only database object and source browser |
| `ThemeManager.cs` | Applies themes to application windows |
| `ThemeProfile.cs` | Theme profile settings, validation, import, and persistence |
| `ThemeEditorForm.cs` | Theme settings, live preview, and profile actions |
| `Oraclover.csproj` | Target framework, versioning, dependencies, and publish behavior |

## Dependencies

- `Oracle.ManagedDataAccess.Core` 23.26.401

## Troubleshooting

### Login fails

- Confirm that the host, port, and service name match the Oracle listener.
- Confirm that Oracle Net can route to the database from the Windows client.
- Try the listener's TCP port instead of TCPS only if the listener supports TCP.
- Verify that the username and password are valid and that the account is unlocked.

### TCPS login fails

- Confirm that the listener supports TCPS.
- Confirm that the required wallet, certificate, and trust configuration exist on the database and client.
- Confirm that the server certificate name matches the host name used by the application.
- Recheck that the Oracle service name is correct.

### A table cannot be edited

- The table may not have a primary key or usable ROWID.
- The connected Oracle user may not have update permission.
- A primary key column, a ROWID column, or another read-only database constraint may prevent editing.
- Use **Enable editing anyway** only when a ROWID-based update is appropriate.

### A SQL statement is not accepted

- Ensure the first non-comment token is a supported Oracle SQL keyword.
- Do not enter a semicolon-separated script or SQL*Plus commands.
- Use the **Commit** and **Rollback** buttons instead of entering transaction-control statements.

## Safety and responsibility

Oraclover can execute DML and DDL, update table data, commit transactions, and implicitly commit DDL. Use a development or test database for unfamiliar operations. Review user permissions and database backup or recovery procedures before making changes to production data.

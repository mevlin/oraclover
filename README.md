# Oraclover

<p align="center">
  <img src="assets/oraclover-icon.png" alt="Oraclover logo" width="128">
</p>

[![CI](https://github.com/mevlin/oraclover/actions/workflows/ci.yml/badge.svg)](https://github.com/mevlin/oraclover/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/mevlin/oraclover)](https://github.com/mevlin/oraclover/releases/latest)
[![License: MIT](https://img.shields.io/github/license/mevlin/oraclover)](LICENSE)

Oraclover is a Windows desktop client for browsing Oracle databases, running SQL,
editing table data, and exporting results to CSV.

Built with C# and Windows Forms on .NET 10, using Oracle Managed Data Access
(ODP.NET Core). An offline demo is available in development builds without a database.

**AI disclosure:** Oraclover was developed mostly with AI assistance using GitHub Copilot. I do not claim that I wrote the code myself.

**Download:** [Latest GitHub release](https://github.com/mevlin/oraclover/releases/latest) · Requires the .NET 10 Desktop Runtime (x64).

**Quick links:** [Getting started](#getting-started) · [Features](#features) · [Screenshots](#screenshots) · [Troubleshooting](#troubleshooting) · [Contact](#contact)

**Community:** [Contributing](.github/CONTRIBUTING.md) · [Support](.github/SUPPORT.md) · [Security](.github/SECURITY.md) · [Code of Conduct](.github/CODE_OF_CONDUCT.md) · [License](LICENSE)

**Development:** CI runs on pushes to all branches and on pull requests.

## Contact

For questions about Oraclover, message **mevlin** on Discord. For security
issues, please follow the [security policy](.github/SECURITY.md).

## Screenshots

These screenshots show fictional data in the read-only offline demo.

![Offline demo showing example order data](assets/demo-data.png)

![Offline demo showing example column metadata](assets/demo-columns.png)

<details>
<summary>More screenshots</summary>

**SQL worksheet**

![Offline demo showing example SQL and results](assets/demo-worksheet.png)

**Object browser**

![Offline demo showing example database objects](assets/demo-objects.png)

**Diagnostics**

![Offline demo showing example user sessions](assets/demo-diagnostics.png)

**Table constraints**

![Offline demo showing example table constraints](assets/demo-constraints.png)

</details>

## Features

<details>
<summary>Database browsing</summary>

- Browse all tables owned by the connected Oracle user.
- Show an estimated row count and allocated table/LOB data size beside each table name. Row counts come from Oracle statistics and may be stale or unavailable; indexes are not included in the size.
- Display the connected username and database host/service in the browser title and header.
- Search the table list and sort it by name, estimated row count, or allocated data size in either direction. Unavailable statistics sort last.
- Use **View > Find table** (Ctrl+Shift+F) or **Filter loaded rows** (Ctrl+F) to jump to either search box. **Refresh current table** (F5) uses the same staged-change warning as the Refresh button.
- Load the first 500 rows by default and show the total row count when more are available; use **Load more rows** to append 500 at a time, or **Load all rows** to reload all matching rows after a warning.
- View table columns, constraints, triggers, indexes, and table details.
- Columns, constraints, and triggers are fetched in the background after a table loads so they are often ready when opened; other metadata loads on first visit. Background fetch failures are logged and can be retried by opening the tab.
- Filter visible text columns with incremental text search.
- Right-click a data cell to inspect its contents in a separate window.
- BLOB and CLOB payloads stay unloaded in the grid. Right-clicking a BLOB loads its full contents and toggles between Base64 and text conversion; the shared encoding selector in the browser header defaults to the detected Oracle database character set when a .NET mapping is available, and also supports Auto-detect, UTF-8, UTF-16, and installed code pages. BLOBs do not intrinsically declare a character set, so Auto-detect or a manual override is available when their encoding differs from the database. Common binary formats and UTF-8/UTF-16 text are identified. BLOBs can also be saved to or imported from a file. When table editing is enabled, BLOB contents can be edited as text or Base64 in the contents window; edits and imported files are staged until committed.
- Apply a custom Oracle `WHERE` condition and `ORDER BY` before the 500-row limit.
- Sort by clicking a column header; the browser reloads the first 500 rows in that order.
- Refresh the current table while optionally preserving filters.
- Export the visible data to CSV. Existing files are replaced only after the export finishes successfully.
- Open more than one browser window for the same connection.
- Use the persistent **Oraclover Main Window** to open browser windows, disconnect all browser windows and log in to another database, or close the application. Closing the main window asks for confirmation.
- Check the database connection every five seconds and retry when connectivity is lost.

</details>

<details>
<summary>Data editing</summary>

- Stage cell edits directly in the data grid.
- Changed cells are marked with a faint yellow background until committed or rolled back.
- Use **Add row** and **Delete row** below the grid to stage inserts and deletions; deleting a selected row requires confirmation and is not bound to a keyboard shortcut.
- Commit staged inserts, edits, and deletions together, or roll them all back.
- For inserted rows, leave columns blank to let Oracle supply their defaults; enter values before committing if every column is blank.
- Tables with primary keys support editing with primary-key-based updates.
- Tables without primary keys can use an explicit ROWID-based editing mode.
- Cell updates check the original values of the edited columns. BLOB updates compare the database value captured when editing began with the current value. Deletes check all loaded columns against their original values, comparing supported text as raw bytes rather than using linguistic collation. If a checked value has changed or the row no longer exists, the transaction is rolled back; refresh and review before retrying. Deletes are unavailable on tables containing BLOB, CLOB, NCLOB, NCHAR, NVARCHAR2, or other column types that cannot currently be checked safely; discarding a newly staged row remains available.
- In an editable table, right-click a BLOB and choose **Open cell contents...** to edit its text or Base64 contents, or import a file. Select **Stage changes**, then use **Commit** to write the BLOB; **Rollback** discards staged BLOB changes.
- Before the application moves to another table or closes, it warns when staged changes have not been committed.
- An invalid cell still being edited also triggers the discard warning when switching tables or closing.

> Editing and transaction actions directly affect the database. Always verify the selected table and the intended changes before committing.

</details>

<details>
<summary>SQL worksheet</summary>

- Write multiple semicolon-separated Oracle SQL statements. Use the play button beside a statement to run it, or **Run all** to execute them in order.
- Highlight SQL keywords, string literals, and comments in the worksheet editor.
- Drag the divider below the SQL editor to resize it relative to the results.
- Query data with `SELECT` and `WITH` statements.
- Query results initially load up to 500 rows. Use **Load more rows** to append the next 500; loaded rows remain in memory. The database cursor stays open until all rows are loaded, another statement runs, a transaction ends, or the worksheet closes.
- Run DML such as `INSERT`, `UPDATE`, `DELETE`, and `MERGE`.
- Run DDL and return a warning before execution.
- Commit or roll back pending DML from the worksheet.
- Receive a warning if uncommitted DML is pending when the worksheet is closed.
- Run the statement at the caret with **Ctrl+Enter**, opt in to retaining up to 200 recent statements, and save favorites.
- SQL execution and worksheet commit/rollback run in the background. The worksheet shows elapsed time while an operation is running.
- History and favorites can be loaded back into the editor or removed; loading asks before replacing existing editor text.

Oracle commits DDL implicitly. DDL execution should therefore be used with care.

</details>

<details>
<summary>Database objects</summary>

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

</details>

<details>
<summary>Diagnostics</summary>

The **Diagnostics** menu includes:

- SQL Worksheet
- Copy Load Timing Report (copies recent table, row-fetch, page-append, metadata-tab, grid-binding, column-sizing, visible time to first paint, and cell-formatting timings to the clipboard)
- Invalid Objects (opens a window to view and refresh compilation errors, or recompile the selected object or all invalid objects in the connected user's schema)
- Blocking Sessions
- Current User Sessions

Blocking Sessions shows the blocker's current SQL, or its previous SQL when idle,
if Oracle still has the text in its shared SQL area. This is not necessarily the
statement that acquired the lock. Viewing it requires access to `GV$SESSION` and
`GV$SQLAREA`. Select a blocker and choose **Kill blocking session...** to request
termination after confirmation; this requires Oracle's `ALTER SYSTEM` privilege.
Uncommitted work is rolled back, which can take time. The list is checked again
before the request, but session state can change concurrently.

In **Current User Sessions**, use Ctrl-click or Shift-click to select one or
more rows, then choose **Kill selected sessions...**. Review the session list
and confirm; results are reported for each session. Killing requires access to
`GV$SESSION` and the `ALTER SYSTEM` privilege. It disconnects clients and rolls
back uncommitted work, including any selected Oraclover sessions. The session
identity and connected user are checked again before each request.

To collect load timings, select the slow table and visit the **Columns**, **Constraints**, **Triggers**, **Indexes**, and **Details** tabs that are slow. Then select **Diagnostics > Copy Load Timing Report** and paste the report into your support message. The report shows the slowest recent operations first, with elapsed milliseconds and row/column counts where available. It includes table names to identify the affected object, but does not include credentials, connection strings, SQL text, or filters.

Single-object recompilation supports procedures, functions, packages and bodies, triggers, types and bodies, views, materialized views, synonyms, and libraries. Other object types are reported as unsupported. Recompilation can affect dependencies and Oracle DDL commits implicitly.

</details>

<details>
<summary>Appearance and windows</summary>

- Oraclover uses the light theme by default when no saved theme exists.
- Use **Appearance...** or the theme editor's **Theme** dropdown to choose any JSON theme in the `themes` folder, including **Light** and **Dark**. Selecting a theme loads its colors and font into the preview.
- `themes\Light.json` and `themes\Dark.json` sit beside the executable and supply the preset colors and fonts. Keep the `themes` folder with the executable when distributing or moving it.
- Customize colors and fonts, then choose **Save profile...** to create a JSON file in the `themes` folder. Choose it from **Theme** to load it, or use **Import profile...** for a file elsewhere. Select **Apply theme** to activate and save the current settings.
- **Reset to default** loads the light theme's colors and font into the preview. Select **Apply theme** to save it, or **Cancel** to discard changes. To restore the original preset files after editing them, copy them from a fresh release or the project's `themes` folder.
- The active theme is stored separately in `%APPDATA%\Oraclover\theme.json`, so existing custom settings remain available. The removed legacy preset is replaced by Light if its unmodified settings were saved.
- Toggle **View > Monospace data grid** to use a fixed-width font for all table data cells, including character and date columns; the setting stays active while switching tables in that browser window.
- Open a separate browser window.
- Browser titles identify the window as a table browser and show the currently loaded table.
- The main window title shows the connection identity, which is also displayed inside database-related windows. Connection identities omit passwords.
- Open and manage multiple SQL worksheets and object browsers.
- SQL worksheets and their browser windows can be brought forward independently.
- Use the main window's **Window** menu to bring an open Oraclover window forward.

</details>

## Requirements

- Windows with the `.NET 10 Desktop Runtime` (x64 for the `win-x64` release)
- Oracle Managed Data Access for .NET, included as a project dependency
- Network access to an Oracle database
- Oracle database credentials with permission to access the required objects

Oracle Database 12c Release 1 (12.1.0.2) or later is the recommended minimum database version for this application. Oracle 10g and 11g are not supported.
Network access and credentials are not required for the offline demo.

## Getting started

### Run a release

1. Download the versioned `Oraclover_YY.MM.DD_win-x64.zip` from the project's Releases section, or use the files in the local `.releases` folder.
2. Extract the ZIP, keeping its `themes` folder beside `Oraclover.exe`, then run `Oraclover.exe` on Windows.
3. Enter the Oracle connection details:
   - Username
   - Password
   - Host name or IP address
   - Port, usually `1521`
   - Service name, such as `ORCL`
4. Keep **Require encrypted TCPS and server verification** enabled when your Oracle listener and wallet/TLS setup support TCPS. For an intentionally unencrypted TCP listener, uncheck it and acknowledge the warning.
5. Select **Login**.

<details>
<summary>Try the offline demo in a development build</summary>

In a Debug build, select **Offline demo** on the login screen to explore without Oracle. The
clearly labeled demo contains fictional data and is read-only. You can browse,
search, sort, inspect table metadata, and export the example data. The worksheet,
object browser, and diagnostics show fixed fictional examples; SQL execution,
database editing, SQL filters, and recompilation are unavailable. Disconnect to
return to the login screen.

</details>

<details>
<summary>Saved connections and local data</summary>

To reuse connection details, enter the username, host, port, service, and TCPS choice and select **Save**. Choose a saved connection from the list to fill those fields, or select **Delete** to remove it. Passwords are never saved and must be entered each time.

The following files are stored beside the executable:

- `connections.json`: saved connection profiles.
- `worksheet.json`: worksheet favorites, the history setting, and any saved history.

SQL may contain sensitive values. Protect these files and remove entries with the
worksheet's **History** or **Favorites** controls. SQL history is disabled by
default, including for existing installations. To record up to 200 statements,
open **History...** and select **Record SQL history**. Failed statements are
also recorded when enabled. Disabling history stops new entries but does not
delete previously saved statements or favorites. Moving the executable to
another directory uses different files. The executable directory must be
writable; storage errors are displayed and logged. Simultaneous application
instances can report a file-lock error if they save at the same time. Temporary
`.json.lock` files are removed when a write completes; older leftover lock files
are removed the next time their associated data is saved.

</details>

<details>
<summary>Managing windows and connections</summary>

The main window remains available alongside the login and browser windows. Use
it to open more browsers, disconnect and log in again, or close Oraclover
(which requires confirmation). Selecting the main window or a browser brings it
in front of other Oraclover windows, but not unrelated applications.

A failed TCPS attempt does not automatically retry over TCP. If the required
.NET 10 Desktop Runtime is missing, Windows displays installation guidance
before the application starts. Install the x64 Desktop Runtime from the
[official .NET 10 download page](https://dotnet.microsoft.com/download/dotnet/10.0).

</details>

### Build and run from source

<details>
<summary>Show source build instructions</summary>

From a terminal in the project directory:

```powershell
dotnet restore
dotnet run
```

Requirements:

- .NET 10 SDK
- Windows Forms development support
- Oracle connectivity

</details>

### Publish a single-file executable

For a local test build without updating `.releases`, run from the project directory:

```powershell
dotnet publish .\Oraclover.TestBuild.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=false -o .\obj\test-build\publish
New-Item -ItemType Directory -Force .\bin\test-build | Out-Null
Copy-Item .\obj\test-build\publish\Oraclover.exe .\bin\test-build\Oraclover.exe -Force
Copy-Item .\obj\test-build\publish\Oraclover.pdb .\bin\test-build\Oraclover.pdb -Force
if (-not (Test-Path .\bin\test-build\themes)) {
    Copy-Item .\obj\test-build\publish\themes .\bin\test-build\themes -Recurse
}
```

This keeps existing test-build themes and requires the .NET 10 Desktop Runtime.

<details>
<summary>Show publishing instructions</summary>

The project uses a framework-dependent, single-file application for `win-x64`, with theme JSON files alongside it:

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=false
```

The project enables single-file compression, which is not supported for framework-dependent publishing. The command-line override disables compression for this publish.

The publish target creates:

- `bin/Release/net10.0-windows/win-x64/publish/Oraclover.exe`
- `.releases/Oraclover.exe`
- `.releases/Oraclover.exe.sha256`
- `.releases/Oraclover_YY.MM.DD_win-x64.zip` and its `.sha256` checksum
- `.releases/icon.ico`
- `.releases/themes/Light.json` and `.releases/themes/Dark.json`

Publishing creates missing default theme files but does not overwrite existing files in `.releases/themes`, preserving customizations.

The ZIP contains `Oraclover.exe`, its checksum, `icon.ico`, and the `themes` folder. Its filename includes the build version, generated from the publish date as `yy.MM.dd`; the executable inside keeps the stable name `Oraclover.exe`. Each publish overwrites `.releases/Oraclover.exe` and the ZIP for that version. To keep multiple same-day builds, give each a unique version, for example `-p:Version=26.12.26.2`.

Verify the executable checksum in PowerShell:

```powershell
$exe = ".\.releases\Oraclover.exe"
$expected = (Get-Content "$exe.sha256").Split(' ')[0]
$actual = (Get-FileHash $exe -Algorithm SHA256).Hash
if ($actual -ne $expected) { throw "Checksum mismatch" }
```

To verify the ZIP instead, set `$exe` to the ZIP path (for example, `.\.releases\Oraclover_YY.MM.DD_win-x64.zip`); the same checksum commands apply.

The checksum detects file changes only when the checksum itself was obtained from a trusted source. It is not a digital signature and does not prove who published the executable. Beta releases are not Authenticode-signed; Windows may show an unknown-publisher warning.

</details>

### Create a GitHub release

<details>
<summary>Show release instructions</summary>

Releases are built and published by GitHub Actions when a version tag is pushed. First merge the release-ready changes, then create and push a tag matching the version, such as:

```powershell
git tag v26.12.26
git push origin v26.12.26
```

The workflow validates the tag, runs the test suite, builds the versioned ZIP, verifies its checksum, and creates a GitHub Release with generated release notes and the ZIP plus checksum attached. Tags must use `vYY.MM.DD` or `vYY.MM.DD.N`; use the optional final number for another build on the same day, such as `v26.12.26.2`. Treat published tags as immutable; use a new version rather than reusing a release tag.

</details>

## Connection security

TCPS is enabled by default in the login window. When TCPS is selected, the application constructs and tests an Oracle TCPS connection with SSL server DN matching. A failed TCPS attempt leaves the login form open and does not trigger a TCP downgrade.

To intentionally use TCP, uncheck the TCPS option before logging in. Oraclover warns that credentials and database traffic may be sent unencrypted. Only use this for a database listener that intentionally uses non-TLS connections on a trusted network.

<details>
<summary>Connection status and error logs</summary>

The browser's connection indicator shows whether the session uses **TCPS** or **TCP**, including while reconnecting. Use **Disconnect** in the main window or a browser window to close the browser windows and return to login; the main window stays open. The browser checks connectivity every five seconds; when it detects a lost connection, it retries and refreshes the table list when the database is reachable again.

Application errors and unhandled exceptions are logged to `Oraclover-errors.log` beside the executable. Open **Diagnostics > Open Error Log** to view it. The log rotates at 5 MB; the previous log is retained as `Oraclover-errors.log.old`. If the executable folder is not writable, the log is written under `%LOCALAPPDATA%\Oraclover`.

</details>

## Using the browser

<details>
<summary>Browser usage, filtering, and editing</summary>

1. Select a table from the table list.
2. Use the text filter to search the currently loaded rows.
3. Use the **WHERE / ORDER BY** field to filter or sort rows in Oracle, then select **Apply**.
4. Use **Refresh** to reload the table.
5. Use **Export CSV** to save the currently displayed rows.
6. Open **Columns**, **Constraints**, **Triggers**, **Indexes**, or **Details** to inspect table metadata.
7. Click a data-column header to reload the first 500 matching rows in that column's sort order.
8. Right-click a cell and choose **Open cell contents...** to view and copy its value in a separate window. Binary values are summarized in the grid and shown as hexadecimal in the viewer. For BLOBs in editable tables, edit the text or Base64 view or import a file, stage the changes in the viewer, then commit them from the table toolbar.
9. In an editable table, use **Add row** to stage a blank grid row and **Delete row** to stage removal of the selected row. Use **Commit** or **Rollback** to finish or discard the staged row operations.

Primary-key and unique-constraint columns are bold in the grid. Primary-key columns are not editable. If a table has no primary key, editing is read-only by default. An optional ROWID mode enables editing when the Oracle row is identifiable by ROWID.

The **WHERE / ORDER BY** field is applied by Oracle before rows are fetched. Enter a condition alone, `ORDER BY TIME` to sort without filtering, or combine them as `STATUS = 'OPEN' ORDER BY TIME DESC`. Sort by multiple columns with commas and optional `ASC` or `DESC` directions. When more rows are available, the status reports a separately queried count, which can differ from the open cursor's snapshot if the table changes. **Load more rows** appends the next 500 without discarding staged edits. **Load all rows** reloads all matching rows after a warning and discards staged changes if confirmed. The separate text-search filter remains local to the loaded rows.

For responsiveness, the browser loads the first 500 rows returned by Oracle by default. When more rows are available, it keeps a database connection and cursor open so subsequent pages use the same query snapshot; these close when exhausted, refreshed, replaced, or the browser closes. Loaded rows remain in memory, and large results can exhaust it or stall the grid. Use **Cancel loading** on the Data tab, or close the browser window, to stop an in-progress fetch. Cancelling a page preserves previously loaded rows and staged changes but closes the cursor; refresh or use **Load all rows** to fetch additional rows. Memory is reclaimed by .NET's garbage collector and may not immediately be returned to Windows. Database `WHERE` and `ORDER BY` conditions and column-header sorting determine which rows are loaded. Text search and CSV export apply to the loaded rows.

The table grid uses buffered drawing to reduce visible repainting. Loading another page batches grid updates while preserving the current cell, scroll position, filters, and staged edits.

Oraclover requests a background garbage collection every five seconds to reclaim unused managed memory. This cannot free rows that are still loaded, and Windows memory usage may not decrease immediately. Garbage collection can also briefly affect responsiveness.

</details>

## SQL worksheet behavior

The worksheet accepts semicolon-separated SQL statements and removes their terminators before execution.
DDL statements implicitly commit in Oracle.

<details>
<summary>Supported statements and transaction behavior</summary>

Supported statement categories:

| Category | Examples | Transaction behavior |
|---|---|---|
| Query | `SELECT`, `WITH` | Results are shown in the grid |
| DML | `INSERT`, `UPDATE`, `DELETE`, `MERGE` | Pending until Commit or Rollback |
| DDL | `CREATE`, `ALTER`, `DROP`, `TRUNCATE`, and others | Oracle commits implicitly |
| Transaction control | `COMMIT`, `ROLLBACK` | Rejected; use the worksheet buttons instead |

**Run all** executes statements in order and stops at the first error or declined DDL warning. The grid displays the last statement's results. DML remains pending until explicitly committed or rolled back; DDL cannot run while DML is pending. PL/SQL blocks and SQL*Plus scripts are not supported.

While a statement or transaction is running, its worksheet remains visible but prevents further commands or closing until the operation completes. The progress indicator is indeterminate: Oracle does not provide a reliable percentage or remaining time for arbitrary SQL. Table commits also run in the background and temporarily disable that browser window. Large result sets still have to be bound and displayed by Windows Forms and can affect responsiveness.

</details>

## Project structure

<details>
<summary>Project files and directories</summary>

| Path | Purpose |
|---|---|
| [Program.cs](./Program.cs) | Application entry point |
| [Forms](./Forms) | Main, login, worksheet, object, library, and theme-editor windows |
| [Forms/DatabaseBrowser](./Forms/DatabaseBrowser) | Browser window, designer, and feature-specific partial classes |
| [Data](./Data) | Local storage, CSV export, and staged-row tracking |
| [Database](./Database) | Connection validation and SQL worksheet parsing and execution |
| [Theming](./Theming) | Theme profiles and application-wide theme management |
| [Diagnostics](./Diagnostics) | Application error logging and log rotation |
| [Oraclover.csproj](./Oraclover.csproj) | Target framework, versioning, dependencies, and publish behavior |

</details>

## Dependencies

- `Oracle.ManagedDataAccess.Core` 23.26.401

## Development

<details>
<summary>Running tests</summary>

See [Build and run from source](#build-and-run-from-source) for setup instructions. Run tests from the repository root with:

```powershell
dotnet test .\Oraclover.slnx -c Release
```

The Oracle integration tests are skipped unless `ORACLOVER_TEST_CONNECTION_STRING` is set in the test process environment. Use an ODP.NET connection string for a disposable test database. By default, tests run synthetic `SELECT` statements from `DUAL` and a table-metadata count; they do not read user table contents or modify data. To test edits and transactions, explicitly set `ORACLOVER_TEST_ALLOW_SCHEMA_CHANGES=1`; this creates and drops a uniquely named scratch table, so use a test schema. Keep credentials out of source files and shared logs.

</details>

## Troubleshooting

<details>
<summary>Login fails</summary>

- Confirm that the host, port, and service name match the Oracle listener.
- Confirm that Oracle Net can route to the database from the Windows client.
- Try the listener's TCP port instead of TCPS only if the listener supports TCP.
- Verify that the username and password are valid and that the account is unlocked.

</details>

<details>
<summary>TCPS login fails</summary>

- Confirm that the listener supports TCPS.
- Confirm that the required wallet, certificate, and trust configuration exist on the database and client.
- Confirm that the server certificate name matches the host name used by the application.
- Recheck that the Oracle service name is correct.

</details>

<details>
<summary>A table cannot be edited</summary>

- The table may not have a primary key or usable ROWID.
- The connected Oracle user may not have update permission.
- A primary key column, a ROWID column, or another read-only database constraint may prevent editing.
- Use **Enable editing anyway** only when a ROWID-based update is appropriate.

</details>

<details>
<summary>A SQL statement is not accepted</summary>

- Ensure the first non-comment token is a supported Oracle SQL keyword.
- Do not enter a semicolon-separated script or SQL*Plus commands.
- Use the **Commit** and **Rollback** buttons instead of entering transaction-control statements.

</details>

## Safety and responsibility

Oraclover can execute DML and DDL, update table data, commit transactions, and implicitly commit DDL. Use a development or test database for unfamiliar operations. Review user permissions and database backup or recovery procedures before making changes to production data.

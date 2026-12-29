# Contributing to Oraclover

Contributions are welcome. For substantial changes, open an issue first to
discuss the problem and proposed approach. For small fixes, a pull request is
fine.

By participating, you agree to follow the project's [Code of Conduct](CODE_OF_CONDUCT.md).

## Before you start

- Check existing issues and pull requests to avoid duplicating work.
- Keep changes focused and explain the user-facing problem they solve.
- Do not include credentials, connection strings, production data, or other
  secrets in source files, test output, screenshots, or issue reports.

## Development setup

Oraclover is a Windows Forms application targeting `net10.0-windows`.
Install the .NET 10 SDK and use a Windows environment to build and run it.
Run a Debug build and select **Offline demo** on the login screen to explore the read-only interface
with fictional data when an Oracle database is unavailable.

From the repository root:

```powershell
dotnet restore .\Oraclover.csproj
dotnet build .\Oraclover.csproj -c Release --no-restore
dotnet test .\Oraclover.slnx -c Release
```

Oracle integration tests are skipped unless `ORACLOVER_TEST_CONNECTION_STRING`
is set in the test process environment. Use a disposable test database and
keep credentials out of the repository and logs. Scratch-table tests also
require `ORACLOVER_TEST_ALLOW_SCHEMA_CHANGES=1`; use a dedicated test schema.

## Pull requests

- Describe the problem, the change, and any relevant testing in the pull
  request.
- Add or update focused tests for behavior you change when practical.
- Run the build and tests above and report any checks you could not run.
- Keep documentation in sync when behavior or setup instructions change.
- Avoid unrelated formatting or refactoring.

Pull requests are reviewed by the maintainer before merging. Please be open to
requested changes and explain any trade-offs that affect database safety,
compatibility, or user data.

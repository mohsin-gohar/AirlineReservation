# SQL Server Integration Setup

The relational integration tests live in `AirlineReservation.Tests/SqlServerIntegrationTests.cs`.
They are reported as **Skipped** (never Passed) unless `SQLSERVER_TEST_CONNECTION` is set.

## Requirements
- SQL Server 2019+ (a SQL Server 2022 Docker container is fine).
- .NET 8 SDK.
- No production database. The fixture derives an isolated database named
  `SkyPulseTest_<guid>` from the supplied connection string, applies the real EF migrations and
  deletes that database afterwards. It never drops or rewrites the database named in the input.

## Local setup (Docker)
```powershell
docker run --name skypulse-sql -e "ACCEPT_EULA=Y" -e "MSSQL_SA_PASSWORD=<STRONG_PASSWORD>" -p 1433:1433 -d mcr.microsoft.com/mssql/server:2022-latest
```
Then:
```powershell
$env:SQLSERVER_TEST_CONNECTION = "Server=localhost,1433;Database=master;User Id=sa;Password=<STRONG_PASSWORD>;TrustServerCertificate=True"
dotnet test AirlineReservation.Tests/AirlineReservation.Tests.csproj --filter "FullyQualifiedName~SqlServerIntegrationTests"
```
Do not commit the password. In CI it comes from the `SQLSERVER_SA_PASSWORD` repository secret.

## Migration verification
```powershell
dotnet ef migrations has-pending-model-changes --project AirlineReservation.csproj
dotnet ef database update --project AirlineReservation.csproj --connection "<CONNECTION>"
```

## What the tests cover
- Fresh database migration and no pending migrations.
- Unique `PaymentOperation.OperationKey` constraint.
- Foreign-key enforcement and `decimal(18,2)` precision.
- `RowVersion` optimistic concurrency.
- Two simultaneous bookings for the last seat (no overselling, no negative inventory).
- Two background workers expiring one hold (release exactly once, correct cabin).
- Payment orchestrator provider-success then local-DB-failure: durable reconciliation evidence,
  no duplicate ledger row, and a retry that never charges twice.

## Current status
**Not executed in this environment:** no SQL Server service, LocalDB or Docker is installed here
(only the `sqlcmd` client). The seven tests are compiled and reported as Skipped. Do not claim
SQL Server verification until they run against a real instance.

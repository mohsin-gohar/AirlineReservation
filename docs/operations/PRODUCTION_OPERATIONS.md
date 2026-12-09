# Production Operations Guide

**Status:** documentation only. Nothing below is claimed to be verified except where explicitly marked.
No real backup/restore or monitoring test has been performed in this environment.

## 1. SQL Server backup
Use SQL Server native backups, e.g.:
```sql
BACKUP DATABASE AirlineReservationDb
TO DISK = 'D:\backups\AirlineReservationDb_full.bak' WITH COMPRESSION, CHECKSUM, STATS = 10;
```
Back up the transaction log regularly if using the full recovery model.

## 2. Retention policy (recommended baseline)
- Daily full backups: 14 days
- Weekly full backups: 8 weeks
- Monthly full backups: 12 months
- Transaction logs: 7 days (if applicable)
Adjust to business/legal requirements.

## 3. Restore procedure
```sql
RESTORE VERIFYONLY FROM DISK = 'D:\backups\AirlineReservationDb_full.bak';
RESTORE DATABASE AirlineReservationDb FROM DISK = 'D:\backups\AirlineReservationDb_full.bak' WITH REPLACE;
```
Restore to an isolated server first, run the application's readiness check, then promote.

## 4. Recovery testing
**Not performed.** A restore drill on a disposable SQL Server instance is required before claiming backups work.

## 5. Deployment prerequisites
- .NET 8 runtime
- SQL Server 2019+ reachable
- Redis 7+ reachable (required in Production for shared session/cache across instances)
- Shared persistent volume mounted at `DataProtection:KeysPath` (session-cookie key ring)
- Reverse proxy/HTTPS termination
- Environment values below

## 6. Environment variables / configuration
| Key | Purpose |
|---|---|
| `ConnectionStrings__DefaultConnection` | SQL Server connection string |
| `ConnectionStrings__Redis` | Redis for distributed session/cache (required in Production) |
| `Redis__InstanceName` | Key prefix when multiple apps share one Redis (default `airline:`) |
| `DataProtection__KeysPath` | Shared persistent directory for the data-protection key ring (required in Production) |
| `DataProtection__ApplicationName` | Stable application name for key isolation (default `AirlineReservation`) |
| `Jwt__Key` | ≥32-char random signing key (required in Production) |
| `Jwt__Issuer`, `Jwt__Audience` | Token issuer/audience |
| `Payment__Provider` | Must name an implemented real gateway in Production (none implemented yet) |
| `Notifications__Provider` | Must be `smtp` in Production |
| `Notifications__Smtp__Host/Port/User/Password` | SMTP transport |
| `Notifications__Smtp__Sender` | Effective sender (canonical; legacy `From` accepted but must not conflict) |
| `Notifications__Smtp__EnableSsl` | Must be `true` in Production |
| `Admin__Email` / `Admin__Password` | First admin provisioning (never a default password) |
| `ForwardedHeaders__KnownProxies/KnownNetworks` | Only trusted proxies |
| `Seed__DemoFlights` | Explicit opt-in demo seeding |

Never commit secrets.

## 7. SMTP setup
Configure the keys above. Startup fails closed in Production when host/port/sender/TLS/credentials are invalid. A real SMTP account is **not** configured in this repository.

## 8. Payment-provider setup
`IPaymentGateway` currently has only `SandboxPaymentGateway` (development/testing). Production startup deliberately fails until a real adapter is implemented and configured. No real provider is integrated.

## 9. Logging
ASP.NET Core logging + `LoggingNotificationDelivery` (development preview only; it never claims a real email was sent). No secrets or full card numbers are logged.

## 10. Health checks
- `GET /health/live` → process liveness.
- `GET /health/ready` → 200 only when the database is reachable and no migrations are pending; 503 otherwise (no connection strings exposed).
Verified locally in Development: both returned 200.

## 10.1 Multi-instance sessions and shared keys
MVC authentication is session-based, so every instance must share both the session data and the
data-protection key ring used to encrypt the session cookie.

- Configure `ConnectionStrings:Redis` (or `Redis:ConnectionString`). The application registers
  `AddStackExchangeRedisCache` and stores sessions in Redis.
- Configure `DataProtection:KeysPath` to a directory on a volume shared by all instances. The key
  ring is written there and reused by every instance (application name must match).
- In **Production** the application now fails closed if Redis or `DataProtection:KeysPath` is
  missing, instead of silently running with single-instance in-memory state.
- Development/Staging without Redis keep using the in-memory cache and are explicitly
  single-instance only.

Verified locally (no Redis server): DI selection, fail-closed validation and real key-ring
materialisation are covered by unit tests. **A live multi-instance Redis deployment was not
executed in this environment.**

## 10.2 Containerized SQL Server + Redis stack
`docker-compose.yml`, `Dockerfile` and `.env.example` are included for a reproducible local/CI stack.

```powershell
Copy-Item .env.example .env   # then edit every placeholder
docker compose up -d mssql redis
# SQL Server is exposed on localhost:14333 for the integration tests
docker compose up -d --build   # full app on http://localhost:8080
```

The compose app runs as `Staging` so the sandbox gateway/logging transport are allowed. For the
SQL Server integration tests:

```powershell
$env:SQLSERVER_TEST_CONNECTION = "Server=127.0.0.1,14333;Database=AirlineReservationDb;User Id=sa;Password=<MSSQL_SA_PASSWORD>;TrustServerCertificate=True;MultipleActiveResultSets=true"
dotnet test AirlineReservation.Tests --filter "FullyQualifiedName~SqlServerIntegrationTests"
```

**Docker is not installed in this environment, so this stack and the SQL Server tests were not
executed here.** The files are provided as the executable path for an environment that has Docker.

## 10.3 Load/performance baseline
`scripts/loadtest.ps1` runs a repeatable local smoke baseline (not a production capacity test):

```powershell
powershell -File scripts/loadtest.ps1 -BaseUrl http://127.0.0.1:5080 -DurationSeconds 15 -Concurrency 8 `
  -OutFile docs/audit/evidence/load/load-baseline-local.json
```

Executed baseline (2026-12-09, 4 vCPU, single machine, Development + in-memory DB, static marketing
pages + search page + `/health/live`): **10,730 requests, 0 failures, ~715 req/s, p50 5.5 ms,
p95 25 ms, p99 128 ms**. Evidence: `docs/audit/evidence/load/load-baseline-local.json`. An isolated,
SQL Server-backed load test at production scale is still outstanding.

## 11. Monitoring requirements
Collect readiness failures, HTTP 5xx, payment operations in `RequiresReconciliation`, failed notifications with attempts, background-worker errors. **No monitoring service is configured or verified.**

## 12. Incident troubleshooting
1. Check `/health/ready`.
2. Inspect application logs by correlation ID.
3. Inspect `PaymentOperations` for `RequiresReconciliation`.
4. Use the admin reconciliation endpoints (Admin-only) after verifying provider evidence.
5. Never delete payment operations to "fix" a mismatch.

## 13. Database migration procedure
```powershell
dotnet ef migrations add <Name> --project AirlineReservation.csproj
dotnet ef database update --project AirlineReservation.csproj --connection "<CONNECTION>"
```
Applications apply migrations at startup via `DbInitializer`; readiness stays unhealthy while migrations are pending. **SQL Server execution is not verified in this environment.**

## 14. Rollback / recovery strategy
- Application: redeploy the previous build artifact.
- Database: restore the last verified backup; EF migrations are not automatically rolled back in production.
- Payment operations: reconcile manually using provider evidence; never assume success/failure from a timeout.

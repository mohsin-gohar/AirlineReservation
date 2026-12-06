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
- Reverse proxy/HTTPS termination
- Environment values below

## 6. Environment variables / configuration
| Key | Purpose |
|---|---|
| `ConnectionStrings__DefaultConnection` | SQL Server connection string |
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

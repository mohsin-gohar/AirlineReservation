# Phase 21 — Security Report

Scope: re-checked the current source (not assumed from old findings). Items already correct are marked VERIFIED;
newly fixed items reference the change.

| Area | Status | Evidence |
|---|---|---|
| Password hashing | **VERIFIED** | `IPasswordHasher<User>`; `AuthController.Register` / `AccountController` store only `PasswordHash`; plaintext `Password` never persisted. |
| JWT signing key | **VERIFIED (config-dependent)** | `AuthController.Token` reads `Jwt:Key`; Production must supply it (missing key throws at first token issuance — fail-closed). |
| Session cookies | **VERIFIED** | `AddSession`: `HttpOnly=true`, `IsEssential=true`, `SameSite=Lax`, `SecurePolicy=Always` in Production. |
| Role-based access control | **VERIFIED** | Admin area uses session `AdminAuthorizeAttribute`; API uses role policies (`AdminClerk`, `Admin`, `BookingAccess`). |
| API authorization / IDOR | **VERIFIED** | `BookingAccess` policy + per-request `UserId == Id` ownership checks; `PaymentController.CanAct` restricts to owner/Admin. |
| CSRF / antiforgery | **VERIFIED** | `[ValidateAntiForgeryToken]` on all state-changing MVC POSTs (booking, check-in, cancel, reschedule, logout, admin override). |
| SQL injection | **VERIFIED** | All queries use EF Core parameterized LINQ; no string-concatenated SQL. |
| XSS / output encoding | **VERIFIED** | Razor encodes by default; no `Html.Raw` on user input. |
| Input validation | **VERIFIED** | Data annotations + controller-side checks (dates, passengers, cities, return route, amounts). |
| Sensitive data exposure | **VERIFIED** | API DTOs exclude `Password`/`PasswordHash`; `PaymentMask.Mask` for card data; no raw card stored/returned. |
| Rate limiting | **VERIFIED** | `public-lookup` fixed-window limiter on reference lookups. |
| Error handling | **VERIFIED** | Global handler + `DbInitializer` try/catch; no stack traces to users. |
| Production secrets | **VERIFIED** | Production requires `Payment:Provider` (implemented) and a real notification provider; sandbox rejected; demo admin only in Development. |
| Payment data masking | **VERIFIED** | `PaymentMask` used on create/confirm/reschedule; API returns masked only. |
| Admin API DTOs | **VERIFIED** | Admin user endpoints project safe fields; no full `User` returned. |
| Notification endpoints | **VERIFIED** | `AdminClerk` policy; no raw PII beyond notification rows. |
| Admin reports authorization mismatch | **FIXED** | `ReportsController` switched from JWT `[Authorize(Policy="AdminClerk")]` to session `[AdminAuthorize(Admin, Clerk)]`. |
| API payment amount integrity | **FIXED** | Server-computed outstanding payable; under/over payment rejected. |

## Notes
- The JWT key and SQL Server remain configuration/infrastructure dependencies; their runtime correctness is
  **NOT TESTED** here (no SQL Server, no token issuance in the test suite).
- No new secrets were introduced; no secrets are committed.
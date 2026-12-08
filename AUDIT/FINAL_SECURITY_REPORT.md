# Airline Reservation System — Final Security Report

**Audited Commit:** `d4a71b030ad7e63273b4e7dc90d93f6dbb7ed7a7`  
**Security Standard Alignment:** OWASP Top 10 (2021)  

---

## Security Control Evaluation

| Security Domain | Control Implementation | Status |
|---|---|---|
| **Authentication** | Password hashing via ASP.NET Core `IPasswordHasher<User>` (PBKDF2/HMAC-SHA256). Session + JWT auth. | **SECURE** |
| **Password Reset** | Single-use 1-hour tokens with secure RNG + SHA256 database hashing. Anti-enumeration responses. | **SECURE** |
| **Authorization** | Server-side `[AdminAuthorize]` on all admin controllers. Ownership checks on booking management. | **SECURE** |
| **Privilege Protection** | Admin UsersController prevents demoting or deleting the last active system administrator. Users cannot self-elevate. | **SECURE** |
| **CSRF Protection** | `[ValidateAntiForgeryToken]` enforced on all state-changing HTTP POST endpoints. | **SECURE** |
| **Data Integrity** | EF Core parameterized queries prevent SQLi. `(FlightId, SeatNumber)` unique index prevents seat overselling. | **SECURE** |
| **Financial Integrity** | Pricing and promo discounts calculated strictly server-side. No client-supplied totals trusted. | **SECURE** |
| **Payment Safety** | `PaymentOrchestrator` uses idempotency keys; card numbers masked (`CardMask`); no raw PCI data stored. | **SECURE** |
| **Rate Limiting** | `[EnableRateLimiting("public-lookup")]` on login, registration, and password recovery endpoints. | **SECURE** |
| **Secret Management** | Zero hardcoded passwords or API keys in repository source code. Configuration loaded via `IConfiguration`. | **SECURE** |

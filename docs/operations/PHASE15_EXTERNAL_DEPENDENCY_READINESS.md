# Phase 15 - External Dependency Readiness

**Date:** 2026-12-06
**Rule:** only presence/absence of configuration is checked. No secret values are printed.
**Status key:** READY AND VERIFIED / CONFIGURED BUT NOT TESTED / MISSING / BLOCKED BY EXTERNAL ACCOUNT OR CREDENTIAL / NOT APPLICABLE

## Payment
| Item | Status | Evidence |
|---|---|---|
| Genuine provider adapter | **MISSING** | Only `SandboxPaymentGateway` exists (development/testing). |
| Provider configuration keys | **MISSING** | No real `Payment:*` provider settings; startup intentionally fails closed in Production. |
| Sandbox/production separation | **READY AND VERIFIED** | Sandbox is not registered as production; production requires an *implemented* provider (currently none). |
| Webhook/signature verification | **NOT APPLICABLE / MISSING** | No real provider, therefore no webhook endpoint. |
| Idempotency + reconciliation documented | **READY AND VERIFIED** | `PaymentOrchestrator`, `PaymentReconciliationService`, admin reconciliation endpoints; unit tests. |
| Fail-safe startup | **READY AND VERIFIED** | `ServiceCollectionExtensions` throws in Production without an implemented provider. |

## SMTP / notifications
| Item | Status | Evidence |
|---|---|---|
| Host/port/TLS/sender/credentials | **MISSING** | No SMTP settings in `appsettings.json`; only Development fallback/logging. |
| Effective sender == validated sender | **READY AND VERIFIED** | `SmtpSettings.ResolveSender` used by validation and delivery; tests. |
| No silent logging fallback in Production | **READY AND VERIFIED** | Production requires `Notifications:Provider=smtp` + valid SMTP config. |
| Real credential presence | **BLOCKED BY EXTERNAL ACCOUNT OR CREDENTIAL** | Requires an SMTP account. |
| No credential leakage in logs | **READY AND VERIFIED** | Error messages contain no credential values; masked card only. |

## Database and sessions
| Item | Status | Evidence |
|---|---|---|
| SQL Server connection configuration | **CONFIGURED BUT NOT TESTED** | `DefaultConnection` points at `.\SQLEXPRESS`; no SQL Server installed here. |
| Production migration procedure | **CONFIGURED BUT NOT TESTED** | Migrations exist and are applied at startup; SQL Server execution is unverified (see Phase 15 report). |
| Shared session/cache provider | **MISSING** | `AddDistributedMemoryCache()` is in-memory; unsuitable for multi-instance production. |
| No production dependence on InMemory DB | **READY AND VERIFIED** | InMemory only when `environment.IsDevelopment()` and `Database:Provider=InMemory`. |

## Backups and monitoring
| Item | Status | Evidence |
|---|---|---|
| Backup configuration/storage | **MISSING** | Only documentation (`docs/operations/PRODUCTION_OPERATIONS.md`). |
| Restore evidence | **MISSING** | No restore drill performed. |
| Application logging | **CONFIGURED BUT NOT TESTED** | ASP.NET Core logging; no central sink configured. |
| Error monitoring/alerting | **MISSING** | No service configured. |
| Health/readiness endpoints | **READY AND VERIFIED** | `/health/live`, `/health/ready` return 200 locally; readiness checks DB + pending migrations. |

## Production security
| Item | Status | Evidence |
|---|---|---|
| HTTPS redirection + HSTS | **CONFIGURED BUT NOT TESTED** | `UseHttpsRedirection`, HSTS outside Development; no HTTPS endpoint exercised here. |
| Trusted proxy forwarded headers | **READY AND VERIFIED (opt-in)** | Only configured proxies/networks are honoured. |
| Secure cookies | **READY AND VERIFIED** | HttpOnly, SameSite=Lax, Secure in Production. |
| JWT production configuration | **CONFIGURED BUT NOT TESTED** | Startup rejects missing/weak/dev keys and requires issuer/audience; no production deployment tested. |
| Admin provisioning | **CONFIGURED BUT NOT TESTED** | `Admin:Email`/`Admin:Password` (or hash) required; no predictable default in Production. |
| Rate limiting | **READY AND VERIFIED (metadata)** | Limiter after routing, attached to public/auth endpoints; live 429 not exercised. |
| Environment-specific settings | **READY AND VERIFIED** | Development-only demo/JWT/InMemory settings separated from `appsettings.json`. |

## Summary
- **Ready and verified:** payment fail-safe, idempotency/reconciliation design, SMTP sender consistency, no logging fallback in Production, health endpoints, cookies, forwarded-header opt-in, environment separation.
- **Missing:** real payment adapter, SMTP account/settings, shared session store, backups, monitoring/alerting.
- **Not tested:** SQL Server, HTTPS deployment, production JWT/admin provisioning.

No external service was configured or contacted with credentials during this phase.

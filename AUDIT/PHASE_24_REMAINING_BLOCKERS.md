# Phase 24 — Remaining Blockers

**Branch:** `phase24-same-day-final-closure`
**Date:** 2026-12-05

| # | Blocker | Type | Required next action |
|---|---------|------|----------------------|
| 1 | FR-07 cabin model | Specification | Obtain APTECH brief (see APTECH_SPECIFICATION_GAPS.md) |
| 2 | FR-11 exact date-range/round-trip | Specification | Obtain APTECH brief |
| 3 | SQL Server migration execution | Infrastructure | No SQL Server instance (no sqlservr.exe); run on real instance |
| 4 | Real payment provider | External | No provider spec/credentials; sandbox only; fail-closed guard in place |
| 5 | SMTP real delivery | External | No SMTP credentials; adapter implemented + unit-testable |
| 6 | Browser E2E full coverage | Tooling | Playwright smoke done (14 screenshots); full flow + axe-core pending |
| 7 | Backups/monitoring/HTTPS/deployment | Infrastructure | Not configured |
| 8 | Nav wrap overlap on Flight/Search (logged-in admin) | Code (cosmetic) | Logout button overlaps banner; force-click works; CSS mitigations applied |
| 9 | External-payment+SQL atomicity | Design limitation | Reconciliation service added; provider status API unavailable in sandbox |
| 10 | dotnet format whitespace | Code (cosmetic) | Pre-existing in ReservationServiceTests.cs; not blocking CI |
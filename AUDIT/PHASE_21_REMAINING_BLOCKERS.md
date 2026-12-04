# Phase 21 — Remaining Blockers

> **HISTORICAL REPORT** — superseded by Phase 23 (`PHASE_23_REMAINING_BLOCKERS.md`). The "CI not run" note is historical; a later Phase 22 CI run succeeded.

These items are **BLOCKED** or **NOT TESTED** and are never reported as COMPLETE.

| # | Item | Status | Reason / Reproduction |
|---|---|---|---|
| 1 | Browser E2E + responsive screenshots (1440/1280/1024/768/430/390/375/360px) | **NOT TESTED** | No Playwright/browser automation available in this environment. Reproduce with `npx playwright test` (or equivalent) against `dotnet run --project AirlineReservation`. |
| 2 | SQL Server clean migration | **NOT TESTED** | No SQL Server instance available. Reproduce: set `Database:Provider=SqlServer` + `ConnectionStrings:DefaultConnection`, then `dotnet ef database update`. |
| 3 | GitHub Actions CI run | **NOT RUN** | Push is not permitted for this task; no workflow run is claimed. Reproduce by pushing `phase21-final-remediation` and opening the Actions tab. |
| 4 | Real payment gateway | **BLOCKED** | No real provider adapter is implemented; production fails closed by design. Sandbox is demo-only. |
| 5 | Real SMTP email delivery | **NOT TESTED** | Only the logging/preview adapter is configured; no SMTP server available. |
| 6 | FR-07 cabin combinations (First/Club/smoking/non-smoking) | **BLOCKED** | The original APTECH assignment brief is absent from the repository; the exact required combinations cannot be verified and are not invented. |
| 7 | FR-11 exact round-trip interaction spec | **BLOCKED** | Same missing-brief dependency. |
| 8 | Real-device / screen-reader accessibility | **NOT TESTED** | No assistive tooling or physical devices available. |
| 9 | Screenshot index images | **BLOCKED** | `SUBMISSION/20-Actual-Screenshots-Index.md` lists intended captures; real captures require a running browser (see #1). |

## What IS verified
- Clean build (0 warnings / 0 errors) and 52/52 automated tests pass.
- All Phase 21 code fixes (A–H, L) are implemented and, where applicable, covered by regression tests.
# Phase 25 — Remaining Blockers

**Branch:** `phase25-complete-project`
**Date:** 2026-12-05

| # | Blocker | Type | Required next action |
|---|---------|------|----------------------|
| 1 | FR-07 cabin classes | Specification | Obtain APTECH brief (`APTECH_SPECIFICATION_GAPS.md`) |
| 2 | FR-11 exact date-range/round-trip | Specification | Obtain APTECH brief |
| 3 | SQL Server migration execution | Infrastructure | No instance; run `dotnet ef database update` on real SQL Server |
| 4 | Real payment provider | External | No provider spec/credentials; sandbox only; fail-closed |
| 5 | SMTP real delivery | External | No credentials; adapter + harness ready |
| 6 | axe-core / full a11y | Tooling | Install axe-core; run scan |
| 7 | Full booking/reschedule E2E | Tooling | Extend Playwright suite |
| 8 | Backups/monitoring/HTTPS | Infrastructure | Configure and test |
| 9 | External-payment+SQL atomicity | Design | Reconciliation added; provider status API unavailable in sandbox |
| 10 | External CDN (fonts/images) blocked in sandbox | Environmental | Not an app defect; verify in normal network |
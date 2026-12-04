# Phase 23 — Remaining Blockers

**Branch:** `phase23-complete-remediation`
**Base:** `815a0edc46523bceb02511a8bbc58c6b59d0eaa5`

| # | Blocker | Type | Reason | Required next action |
|---|---------|------|--------|----------------------|
| 1 | FR-07 cabin model (First/Club/smoking/non-smoking) | Specification | Original APTECH brief missing from repo | Obtain official brief; then implement inventory/fares/UI/validation/migration/tests |
| 2 | FR-11 exact date-range/round-trip interaction | Specification | Original brief missing | Obtain official brief |
| 3 | SQL Server migration execution | Infrastructure | No SQL Server instance available | Run `dotnet ef database update` on a real instance; verify empty DB, upgrade, restart, idempotency |
| 4 | Real payment provider | External dependency | No provider spec/credentials; sandbox only | Implement + configure a genuine adapter; keep fail-closed until then |
| 5 | SMTP real delivery | External dependency | No SMTP credentials | Configure and test send/retry/exhaustion |
| 6 | Browser/UI/accessibility automation | Tooling | No browser automation in environment | Run axe-core + real-device tests at required breakpoints |
| 7 | Backups/monitoring/HTTPS deployment | Infrastructure | Not configured | Configure and test |
| 8 | External payment + SQL atomicity | Design limitation | Two-phase external/DB cannot be one transaction | Add reconciliation/compensation job for incomplete external operations |

## Code work vs external dependency
- Items 1–2: specification (documentation) dependency.
- Items 3–7: infrastructure/external dependency.
- Item 8: code work (reconciliation job) — not implemented this phase.
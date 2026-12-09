# Remaining External Blockers

**Branch:** `fix/remaining-production-completion` (see `git log -1` for the tip)

| # | Blocker | Type | Required next action |
|---|---|---|----------------------|
| 1 | FR-07 cabin classes (First/Club/smoking/non-smoking) | Specification | Obtain official APTECH brief |
| 2 | FR-11 date-range/round-trip interaction | Specification | Obtain official APTECH brief |
| 3 | SQL Server migration + 7 integration tests | Infrastructure | Provision SQL Server 2022 (container or local); set `SQLSERVER_TEST_CONNECTION` |
| 4 | Real payment provider | External | Implement adapter + credentials; remove fail-closed only after verified |
| 5 | SMTP real delivery | External | SMTP host/port/sender/credentials |
| 6 | Live multi-instance session test | Infrastructure | Redis + shared keys are implemented and unit-tested; run `docker compose up` and ≥2 app instances |
| 7 | Database backups & restore | Infrastructure | Schedule, encrypt, test restore in isolated env |
| 8 | Monitoring & alerting | Infrastructure | Configure provider + credentials |
| 9 | HTTPS/HSTS live | Infrastructure | Configure reverse proxy + cert |
| 10 | Production-scale load test | Infrastructure | Isolated SQL Server/Redis environment; local baseline already executed (`docs/audit/evidence/load/`) |
| 11 | Screen-reader / full keyboard audit | Tooling | Manual + assistive tech |
| 12 | Penetration test | External | Engage tester |

Code support for #6 (Redis distributed cache + shared data-protection key ring) and a local
baseline for #10 are now in place. Items #3/#6/#10 still need an environment with Docker or a
provisioned server; the remaining items are external services, specifications or manual audits.
No item is claimed as verified until it is actually executed.
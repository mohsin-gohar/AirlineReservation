# Remaining External Blockers

**Branch:** `fix/remaining-production-completion`
**HEAD:** `05b68bbfcf7889408105fe19687346ef5b990f12`

| # | Blocker | Type | Required next action |
|---|---------|------|----------------------|
| 1 | FR-07 cabin classes (First/Club/smoking/non-smoking) | Specification | Obtain official APTECH brief |
| 2 | FR-11 date-range/round-trip interaction | Specification | Obtain official APTECH brief |
| 3 | SQL Server migration + 7 integration tests | Infrastructure | Provision SQL Server 2022 (container or local); set `SQLSERVER_TEST_CONNECTION` |
| 4 | Real payment provider | External | Implement adapter + credentials; remove fail-closed only after verified |
| 5 | SMTP real delivery | External | SMTP host/port/sender/credentials |
| 6 | Shared session store | Infrastructure | Configure Redis/DB session; test multi-instance |
| 7 | Database backups & restore | Infrastructure | Schedule, encrypt, test restore in isolated env |
| 8 | Monitoring & alerting | Infrastructure | Configure provider + credentials |
| 9 | HTTPS/HSTS live | Infrastructure | Configure reverse proxy + cert |
| 10 | Load/performance test | Infrastructure | Isolated environment |
| 11 | Screen-reader / full keyboard audit | Tooling | Manual + assistive tech |
| 12 | Penetration test | External | Engage tester |

None of the above can be resolved from code alone. All code-fixable work is complete.
# PHASE EXECUTION PLAN — 16 REPAIR PHASES

**Source:** Phase 0 audit → consolidated repair roadmap
**Owner:** OpenCode — Principal Software Architect & Lead QA Engineer
**Status:** Phase 0 in progress; phases 1–16 sequenced.

---

## Phase Dependency Order

```
Phase 0 → Phase 1 → Phase 2 → Phase 3 → Phase 4 → Phase 5 → Phase 6
    ↓
Phase 7 → Phase 8 → Phase 9 → Phase 10 → Phase 11 → Phase 12
    ↓
Phase 13 → Phase 14 → Phase 15 → Phase 16
```

Each phase must be **completed and verified** before the next begins.

---

## Phase Briefs

| Phase | Title | Objective | Key Deliverables |
|---|---|---|---|
| 0 | Repository baseline and master audit | Read-only baseline, evidence, findings | `AUDIT/MASTER_AUDIT.md`, `AUDIT/REPOSITORY_INVENTORY.md`, `AUDIT/APTECH_REQUIREMENTS_MATRIX.md`, `AUDIT/SECURITY_FINDINGS.md`, `AUDIT/BUG_LEDGER.md`, `AUDIT/PRODUCTION_READINESS.md`, `AUDIT/PHASE_EXECUTION_PLAN.md` |
| 1 | Architecture and code quality | Clean layering, DI, thin controllers, async, naming, error handling, nullable, warnings | `PHASE_01_REPORT.md` |
| 2 | Authentication and account security | Password hashing, JWT, sessions, reset, lockout, rate limit, guest rules | `PHASE_02_REPORT.md` |
| 3 | RBAC and authorization | Guest/User/Clerk/Admin matrix, policies, ownership, 401/403 API | `PHASE_03_REPORT.md` |
| 4 | Database and EF Core integrity | Migrations, indexes, constraints, seeds, transactions | `PHASE_04_REPORT.md` |
| 5 | Aptech flight search requirements | All search capabilities tested | `PHASE_05_REPORT.md` |
| 6 | Booking, blocking and confirmation | Inventory safety, atomic ops, duplicate protection | `PHASE_06_REPORT.md` |
| 7 | Payment, refund and financial integrity | Gateway abstraction, idempotency, audit trail | `PHASE_07_REPORT.md` |
| 8 | Cancellation and rescheduling | Atomic flows, refund correctness | `PHASE_08_REPORT.md` |
| 9 | Passenger profiles and SkyMiles | Profile fields, loyalty, transactions | `PHASE_09_REPORT.md` |
| 10 | Admin and reservation clerk system | Full admin/clerk workflows | `PHASE_10_REPORT.md` |
| 11 | Notifications and background processing | Delivery, retry, idempotency | `PHASE_11_REPORT.md` |
| 12 | UI/UX and responsive frontend | Public + admin UI audit, Playwright | `PHASE_12_REPORT.md` |
| 13 | API and integration testing | Endpoint coverage, negative tests | `PHASE_13_REPORT.md` |
| 14 | Security hardening | OWASP remediation | `PHASE_14_REPORT.md` |
| 15 | Performance, reliability and observability | Baselines, load tests, health checks | `PHASE_15_REPORT.md` |
| 16 | Production release and final acceptance | Final sign-off evidence | `FINAL_AUDIT.md`, `FINAL_APTECH_COMPLIANCE.md`, `FINAL_SECURITY_REPORT.md`, `FINAL_TEST_REPORT.md`, deployment/rollback/backup guides, `RELEASE_CHECKLIST.md` |

---

## Phase Grouping of Audit Findings

| Group | Phases | Findings |
|---|---|---|
| Security-critical | 2, 3, 14 | Demo admin creds, JWT fallback, API admin entity leakage, RBAC inconsistency, IDOR, secrets |
| Data integrity | 4, 6, 7, 8 | Migrations, overselling, transactions, refunds, atomicity |
| Functional / Aptech scope | 5, 6, 8, 9, 10, 11, 12 | Flight search completeness, booking lifecycle, cancellation, reschedule, notifications, admin |
| Quality / architecture | 1, 12, 13, 15 | Layering, warnings, API tests, performance |
| Release | 16 | Production readiness evidence |

---

## Working Rules (re-stated per phase)

1. Read existing code before changing.
2. Do not break existing working behavior.
3. Reproducible test per bug.
4. Run relevant tests after fix.
5. Verify migrations/DB integrity.
6. Update phase report + TODO ledger after each phase.
7. Do not declare phase complete unless done.
8. No force push / destructive reset / production DB changes.
9. Per-phase summary + remaining blockers.
10. No unrelated changes inside a phase.

---

## Phase 0 Completion Gate

Phase 0 may hand off to Phase 1 only when:

- [ ] Master audit report finalized with file-level evidence.
- [ ] Repository inventory finalized.
- [ ] Aptech requirements matrix verified.
- [ ] Security findings captured with severity + remediation.
- [ ] Bug ledger captured.
- [ ] Production readiness snapshot captured.
- [ ] Execution plan approved.

**Current status:** IN PROGRESS — awaiting finalization of Phase 0 documents and build evidence.

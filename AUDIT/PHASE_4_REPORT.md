# PHASE 4 — REPORT: Database and EF Core Integrity

**Phase:** 4 of 16
**Status:** IN PROGRESS

---

## Phase 4 Objectives

- Review ApplicationDbContext, entities, relationships, FKs, delete behaviors, indexes, unique indexes, decimal precision, string lengths, enum mappings, migration history, model snapshot drift, seed data/init.
- Every migration safe and reproducible.
- No destructive migration without explicit data-preservation strategy.
- Never use EnsureDeleted in production.
- No unsafe runtime schema mutation.
- Seed operations idempotent.
- Realistic, future-dated development fixtures.
- Keep development test identities out of production.
- All model changes have matching migrations.
- Verify clean DB creation and existing DB upgrade.
- Test rollback / documented recovery.
- Backup and restore test instructions.

---

## Phase 4 Baseline Evidence

| Check | Result |
|---|---|
| `EnsureDeleted` in source | **NONE FOUND** ✅ |
| `EnsureCreated` in source | **NONE FOUND** ✅ |
| DbInitializer strategy | `MigrateAsync` (idempotent migrations) + idempotent demo hash ✅ |
| Model snapshot drift | Under observation (migration 20260910200340 designer vs snapshot) |
| Seed dates | Flights seeded with mixed past/future dates (2026 historical, 2030 future) — **open remediation** |

---

## Phase 4 Status

**Phase 4 status:** IN PROGRESS — baseline checks complete; seed-date remediation and migration verification pending.

> **Update (2026-12-01):** BUG-001 (orphan migration designer) fixed in Phase 0/1; DbContext clean of `EnsureDeleted`/`EnsureCreated`; `MigrateAsync` confirmed. Seed-date remediation remains open and now directly impacts Phase 5 flight-search acceptance.

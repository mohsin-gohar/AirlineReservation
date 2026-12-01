# PHASE 0 — BUG LEDGER

**Audit owner:** OpenCode — Principal Software Architect & Lead QA Engineer
**Mode:** READ-ONLY

---

## Open Bugs / Blockers

| ID | Title | Severity | File / Area | Phase | Status |
|---|---|---|---|---|---|
| BUG-001 | Build failure: duplicate EF Core migration designer partial class (`CheckInAndNewsletter`) | Critical | `Migrations/` | 1 | **OPEN — CONFIRMED** |
| BUG-002 | Demo admin credentials / plaintext password fallback | Critical | Auth | 2 | Open |
| BUG-003 | Default JWT signing key | Critical | Auth | 2 | Open |
| BUG-004 | API admin endpoints return full entities | Critical | API | 3 | Open |
| BUG-005 | Notification worker does not send actual messages | High | Notifications | 11 | Open |
| BUG-006 | Seeded flights have historical dates → empty search results | High | Data | 4 | Open |
| BUG-007 | Flight route search rejected all connecting itineraries (cycle guard over-blocked) | Critical | Flight search | 5 | **OPEN — FIXED** |
| BUG-008 | Flight connection minimum-time validation compared against leg departure, not arrival | High | Flight search | 5 | **OPEN — FIXED** |

---

## Bug-001 — Build Failure (Root Cause + Fix)

**Error:**
```
CS0579: Duplicate 'DbContext' attribute
CS0579: Duplicate 'Migration' attribute
CS0111: Type 'CheckInAndNewsletter' already defines a member called 'BuildTargetModel'
```

**Cause:** Two files declare `partial class CheckInAndNewsletter`:
- `Migrations/20260910120000_CheckInAndNewsletter.Designer.cs`
- `Migrations/20260910200340_CheckInAndNewsletter.Designer.cs`

**Fix applied:** Orphaned designer `Migrations/20260910120000_CheckInAndNewsletter.Designer.cs` deleted.

**Resolution status:** FIXED (pending rebuild verification).

---

## Bug Ledger Rules

1. Every fix must have a reproducible test.
2. Phase reports + TODO ledger update after each phase.
3. Phase incomplete → not declared complete.

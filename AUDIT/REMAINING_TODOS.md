# PHASE 5 — REMAINING TODOS

**Phase:** 5 of 16

---

## Phase 5 Outstanding Work

1. **Seed date refresh (Phase 4 remediation):** flight fixtures should be future-dated so flight search returns operational results; requires seed/migration update.
2. **Distance display in UI:** nearest serviced city + distance surfaced server-side; render in Search/Results chips.
3. **Round-trip booking pairing:** onward + return flight selection flow ("check one box each") → booking persistence.
4. **Multi-leg booking persistence:** connecting itineraries currently book the departure leg; full itinerary booking (legs + stopovers) is Phase 6.
5. **Full travel class matrix:** Business/First/Club/Smoking/Non-smoking combinations beyond Economy/Business.
6. **Automated tests:** create test project; execute Phase 5 test plan; record evidence in `TEST_EVIDENCE.md`.
7. **E2E/browser verification:** run app, exercise search flows (guest, registered, ambiguity, unserviced, routes, round trip).

## Cross-phase pending items (unchanged)

- Phase 6+ reservation/booking completion.
- Phase 7+ admin/config completion.
- Phase 8+ notification center.
- Phase 9+ frontend polish.
- Phase 10+ API completion.
- Phase 11+ security hardening.
- Phase 12+ production readiness.


## Phase 12 Premium Aviation Visual Redesign (2026-12-02)
- Applied wwwroot/css/aviation.css global design system + homepage hero + two-level header + admin retheme. Build 0/0, 16/16. 
- Deliverables AUDIT/AVIATION_DESIGN_SYSTEM.md, UI_REDESIGN_PAGE_MAP.md, PHASE_12_VISUAL_REDESIGN_REPORT.md, UI_VISUAL_REGRESSION_REPORT.md, ACCESSIBILITY_REPORT.md, SCREENSHOT_EVIDENCE.md, evidence/ui-redesign/. 
- **Open (not closed):** UI-012 residual contrast/heading; full Playwright E2E; real-device + viewport verification; real SQL Server; image-generation/licenses; CF-001/BUG-006; CF-002; CF-003; CF-004. **Not pushed.**


## Phase 13 (2026-12-02)
See AUDIT/PHASE_13_REMEDIATION_REPORT.md. Branch epair/phase-13-production-hardening. Build 0/0, 19/19. Premium-blue palette; CF-002 open (return disabled); CF-003 partly; CF-001/004; UI-012; real SQL/E2E/real-device/security review not verified. NOT production-ready; not pushed.


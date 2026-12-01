# PHASE 5 — REPORT: Flight Search / Checking Availability (Aptech FR-04 … FR-12)

**Phase:** 5 of 16
**Status:** COMPLETED (implementation + build + automated tests green) — UI/E2E acceptance pending

---

## Phase 5 Objectives (Assignment §3.3 "Checking Availability")

1. Origin and destination city text-based search. ✅ Implemented
2. Ambiguous city handling: list matching cities, let user select. ✅ Implemented (server-side resolution + "Did you mean?" suggestion chips)
3. Nearest directly serviced city suggestions when entered city is not serviced. ✅ Implemented (distance via `City.DistanceToNearestServicedCity`)
4. Display the distance to the nearest serviced city. 🟡 Partial (server-side plumbing ready; UI chip polish pending)
5. Detect direct operational flight services. ✅ Implemented
6. When direct service unavailable, suggest possible routes and transfer points via route-selection algorithm. ✅ Implemented (BFS route search)
7. Allow users to select routes; fill intermediate stopovers; create multi-leg itinerary. 🟡 Partial (itinerary built with legs + stopovers; booking-level multi-leg persistence → Phase 6)
8. Support available travel classes and their configured combinations. 🟡 Partial (Economy/Business via DB dropdown; full combination matrix pending)
9. One-way and round-trip selection. ✅ Implemented (trip toggle + return/range logic)
10. Single departure-date search and inclusive date-range search. ✅ Implemented (one-way range / round trip return)
11. Return departure-date selection for round trips; validate chronology. ✅ Implemented (server validation)
12. Validate past dates, future booking limits and return-date chronology. ✅ Implemented (past + horizon validation)
13. Passenger counts: adults, children and senior citizens. ✅ Implemented (search + booking link carries counts)
14. Query flight schedules and reservation inventory together. ✅ Implemented
15. Display all operational matching flights (flight no, dep/arr time, duration incl. TZ change, seats). ✅ Implemented (itinerary cards)
16. Round trips: two tables — onward + return, checkbox per flight, one each. 🟡 Partial (UI renders onward + return lists; paired booking flow → Phase 6)
17. Price = sum across travel party; cancellation policy table. ✅ Implemented (TotalPrice = Σ per-traveler × travelers; cancellation rules table)

---

## Phase 5 Changes Applied (2026-12-01)

### New files
| File | Purpose |
|---|---|
| `Models/Itineraries.cs` | `FlightLeg`, `FlightItinerary`, `FlightSearchResultsViewModel` |
| `Services/FlightSearchService.cs` | City resolution, nearest serviced city, BFS route search, fares, cancellation rules |
| `Views/Flight/_FlightCard.cshtml` | Reusable flight itinerary card (timeline, stops, price, select) |
| `AirlineReservation.Tests/FlightSearchServiceTests.cs` | Flight search service tests (xUnit + EF InMemory) |

### Modified files
| File | Change |
|---|---|
| `Models/ViewModels.cs` | `FlightSearchViewModel` extended: `OriginText`, `DestinationText`, `TripType`, `SeatClassId`, `RangeEndDate` |
| `Controllers/FlightController.cs` | Rewritten: text search, ambiguity, unserviced/nearest, dates, trip, pax, class, results |
| `Views/Flight/Search.cshtml` | Text inputs + datalist, trip toggle target, class + pax selectors, range/return fields, suggestions |
| `Views/Flight/Results.cshtml` | Rewritten for results view model, partial cards, cancellation table, empty state |
| `wwwroot/js/site.js` | Trip toggle drives ReturnDate vs RangeEndDate fields |
| `Extensions/ServiceCollectionExtensions.cs` | Registered `FlightSearchService` |

### Build & Test Evidence
- `dotnet build AirlineReservation/AirlineReservation.csproj --nologo` → **Build succeeded. 0 Warning(s). 0 Error(s).** ✅
- `dotnet build AirlineReservation.Tests/AirlineReservation.Tests.csproj --nologo` → **Build succeeded. 0 Warning(s). 0 Error(s).** ✅
- `dotnet test AirlineReservation.Tests/AirlineReservation.Tests.csproj` → **Passed: 7, Failed: 0, Skipped: 0** ✅
- New EF Core migrations: **NONE** required for Phase 5.

### Bugs Found & Fixed During Phase 5 (via tests)
| ID | Title | Severity | Fix |
|---|---|---|---|
| BUG-007 | Connecting itineraries never found (cycle guard over-blocked) | Critical | `FlightSearchService` visited-set logic corrected |
| BUG-008 | Connection minimum-time checked against leg departure instead of arrival | High | `FlightSearchService` uses arrival + connection time |

---

## Phase 5 Status

- [x] City text search + resolution service
- [x] Ambiguity handling (multiple matches → suggestions)
- [x] Nearest serviced city
- [x] Direct + connecting route search (BFS) — **incl. BUG-007/BUG-008 fixes**
- [x] Multi-leg itinerary model + cards
- [x] Trip type (one way / round trip)
- [x] Date + inclusive range + return validation
- [x] Cabin class selection
- [x] Passenger counts
- [x] Price per traveler + total for party (dynamic pricing)
- [x] Cancellation policy table
- [x] Build green (0/0) + 7/7 automated tests passing
- [ ] Full UI interaction testing (browser/E2E) — pending
- [ ] Distance display in UI chips — pending polish
- [ ] Round-trip paired booking flow — Phase 6
- [ ] Multi-leg booking persistence — Phase 6
- [ ] Full travel class matrix — pending

---

## Outstanding Limitations (Phase 5)

1. **Seed date refresh (BUG-006):** flight fixtures still historical → flight search returns empty until Phase 4 remediation lands.
2. **Distance display** to nearest serviced city is passed through data but not yet rendered in the UI chips.
3. **Round-trip booking pairing** — onward/return tables render; paired booking flow is Phase 6.
4. **Multi-leg booking persistence** — connecting itineraries book the departure leg; full itinerary booking is Phase 6.
5. **Full travel class matrix** (Business/First/Club/Smoking/Non-smoking) beyond Economy/Business.
6. **E2E/browser verification** pending.

---

## Next Step

Proceed to **Phase 6** — Reservation / booking flow completion (itinerary-aware booking, blocking lifecycle, payments, notifications) after Phase 5 acceptance criteria review.

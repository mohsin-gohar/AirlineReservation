# Algorithms

## A. Availability / Route Search (FlightSearchService)
1. Bound the search to `[departure.Date, (rangeEnd ?? departure).Date]` inclusive; upper time bound is the end day + 1 (exclusive).
2. Keep only `Scheduled` flights with enough seats in the requested cabin and departure ≥ requested datetime.
3. Direct: any usable leg whose origin = origin and destination = destination.
4. Connecting: BFS over legs; a next leg must depart ≥ previous arrival + `MinConnectionMinutes`, must not revisit a city, and the path length ≤ `MaxJourneyLegs`.
5. Price = Σ per-leg effective fare; total = price × travelers.

## B. Fare (FareCalculator)
- Effective fare = `CurrentPrice` (fallback `TicketPrice`) with a 10% advance-purchase discount when departure ≥ 21 days out.

## C. Booking (ReservationService.CreateAsync)
1. Validate flight(s), cabin inventory on **every** leg, and passenger manifest.
2. Charge the combined total through the gateway (idempotent key) before touching inventory.
3. Decrement seats on every leg; create one `Itinerary` and one `Booking` per leg sharing it.
4. Single `SaveChanges` keeps booking + payment + seats atomic (RowVersion concurrency).

## D. Cancellation Refund (corrected in Phase 17)
- `netCharged` = Σ completed charges − Σ completed refunds across the journey.
- `refund = min(netCharged, netCharged × policy%)` — **never** the sum of per-leg totals (which double-counts the return fare).
- SkyMiles reversed = `round(netCharged × refund / netCharged)` = proportional to the actual refund.

## E. Hold Expiry (background, corrected in Phase 17)
- Group blocked active bookings by `ItineraryId` (or booking id when none). If the group's earliest departure ≤ now + 14 days, cancel **all** legs together and release every seat.
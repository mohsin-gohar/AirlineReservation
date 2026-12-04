# Phase 23 — Financial Integrity Report

**Branch:** `phase23-complete-remediation`
**Base:** `815a0edc46523bceb02511a8bbc58c6b59d0eaa5`

## A. Durable lifecycle operation identity (P1A)

**Defect:** Fixed idempotency keys `refund:{bookingId}` and `reinstate:{bookingId}` collide across repeated cancel/reinstate cycles; a second cancellation reused the first refund key and a second reinstatement was mistaken for the first.

**Fix:**
- New entity `Models/LifecycleOperation.cs` (`LifecycleOperationType { Cancellation, Reinstatement }`), table `LifecycleOperations`.
- Unique index on `OperationKey`; index on `(BookingId, OperationType)`; self-FK `ReversesOperationId` (SetNull).
- Cancellation key: `cancel:{bookingId}:{seq}` (seq = prior cancellations + 1).
- Refund payment key: `refund:{cancelOpKey}`.
- Reinstatement key: `reinstate:{cancelOpKey}` with `ReversesOperationId` = the reversed cancellation.
- `CancelAsync(userId, bookingId, cancellationOperationKey?, ct)` — explicit key replays idempotently; unknown key rejected; new cancellation derives a new key.
- Reinstatement selects the **latest** cancellation for the booking (correct across cycles).

**Regression tests:** `Phase23LifecycleTests` (Buy→Cancel→Reinstate; SecondCycle new identity; repeated cancel idempotent; new cancel after reinstatement; partial refund; blocked booking).

## B. Partial-refund SkyMiles consistency (P1B)

**Defect:** Cancellation reversed miles proportional to refund, but reinstatement re-awarded the full booking price → partial refund + reinstatement created more miles than were reversed.

**Fix:**
- `LifecycleOperation.MilesReversed` records the exact reversal.
- `AddMilesAsync` uses `Math.Round` (1 mile per currency unit, consistent both directions).
- Reinstatement re-awards exactly `cancelOp.MilesReversed` via `AwardMilesAsync`; never the full price.
- Full/partial/zero refunds and blocked bookings all covered by tests asserting exact balances.

## C. Admin reinstatement validation (P1C)

`ValidateReinstatementAsync` rejects reinstatement (no seat/balance/status change) when:
- any journey leg missing, not `Scheduled`, or departed;
- itinerary group inconsistent (status/cabin/passenger counts) or legs incomplete;
- insufficient cabin inventory on any leg;
- no cancellation/refund history exists.

Exact recollect amount = the refund recorded for the reversed cancellation.

**Tests:** `Phase23ReinstatementValidationTests` (flight cancelled after cancel; departed; insufficient seats; no cancellation history).

## D. Distributed concurrency (P1D)

- In-process `SemaphoreSlim` retained as fast path; **durable** backstop is the DB unique index on `LifecycleOperations.OperationKey` and the existing unique index on `Payments.IdempotencyKey`.
- Two application instances cannot create duplicate lifecycle operations or duplicate payments.
- Limitation: external payment + SQL changes are **not** one atomic transaction; reconciliation of incomplete external operations remains a documented operational limitation (see Remaining Blockers).

## E. PaymentController charge/refund race (P1E)

**Defect:** After a concurrent `DbUpdateException`, the code returned `Ok()` merely because a row with the same key existed, without comparing stored operation details.

**Fix (both Charge and Refund):**
- Pre-check and in-transaction recheck compare `Amount` **and** `TransactionType`.
- Catch path loads the existing row and compares stored details: same key + same details → original result; different amount/type → HTTP 409; no row → HTTP 500.
- Never returns 200 merely because a row exists; never records a failed payment as completed; amounts always server-authoritative.

**Tests:** `Phase23ReinstatementValidationTests` (same key different operation type → 409 for both charge and refund) plus existing idempotency tests.
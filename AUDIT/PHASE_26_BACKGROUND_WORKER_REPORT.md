# Phase 26 — Background Worker Report

**Branch:** `phase26-final-remediation`

## Durable claims
- Holds: atomic conditional `ExecuteUpdateAsync` sets `HoldReleasedAt` + Cancelled; only the winner (affected == 1) releases seats.
- Notifications: atomic lease via `NextRetryAt`; only the winner delivers.
- Process-local locking is no longer the correctness mechanism.

## Delivery guarantee
At-least-once with a 5-minute lease; a crash after claim may cause one duplicate — documented, not hidden.

## Result handling
Transport `NotificationDeliveryResult.Success == false` → not marked Sent; retry with backoff.

## Tests
`Phase26BackgroundWorkerTests` (3).

## Note
The InMemory provider cannot translate `ExecuteUpdate`; the worker branches to a single-threaded equivalent for tests. Relational atomicity is NOT proven by InMemory tests.
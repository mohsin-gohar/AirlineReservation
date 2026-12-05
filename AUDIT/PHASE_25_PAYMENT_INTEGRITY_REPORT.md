# Phase 25 — Payment Integrity Report

**Branch:** `phase25-complete-project`
**Date:** 2026-12-05

## Durable operation state machine
`Models/PaymentOperation.cs` + `PaymentOperationStatus { Pending, ProviderSucceeded, LedgerRecorded, Failed, RequiresReconciliation, Reconciled }`.

Flow in `ApiBookingControllers.Charge/Refund`:
1. Insert `PaymentOperation` (Pending) and persist **before** the gateway call.
2. Provider success → `ProviderSucceeded` + `ProviderTransactionId`.
3. Ledger row saved → `LedgerRecorded`.
4. Provider failure → `Failed` (+ reason), transaction rolled back.
5. `DbUpdateException` with no ledger row → `RequiresReconciliation` (never a false success, never a silent retry).
6. Concurrent same-key winner → `Reconciled` with note.

Unique index on `OperationKey` is the durable cross-instance backstop; no DB transaction is held across the external call.

## Reconciliation integration (no longer unused)
- Registered in DI (`AddScoped<PaymentReconciliationService>`).
- Admin-only endpoints: `GET /api/admin/payment-operations/pending-reconciliation`, `POST /api/admin/payment-operations/{operationKey}/reconcile`.
- `ReconcileAsync` is idempotent, verifies a **matching completed ledger row** (not merely any row with the key), and never re-issues a charge. Ambiguous operations stay `RequiresReconciliation`.

## API integrity
Server-computed outstanding balance; same key+same details → original result; different amount/type → 409; unrelated DB failure → 500; provider success + ledger failure → 500 + RequiresReconciliation.

## Tests
`Phase24ReconciliationTests` (5), `Phase25ApiSafetyTests` (reconcile visibility), plus existing idempotency/conflict tests.

## Not verified
Real provider (none configured; Production fail-closed). SQL Server relational concurrency not executed.
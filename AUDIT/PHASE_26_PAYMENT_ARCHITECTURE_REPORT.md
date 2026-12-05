# Phase 26 — Payment Architecture Report

**Branch:** `phase26-final-remediation`

## Authoritative flow
`PaymentOperation` (Pending→ProviderSucceeded→LedgerRecorded→Failed→RequiresReconciliation→Reconciled) is persisted BEFORE the gateway call and committed independently; the provider is called outside any DB transaction. Unique `OperationKey` index is the cross-instance backstop.

## Paths covered
Charge, Refund (API `PaymentController`); purchase, reschedule fare difference, cancellation refund, reinstatement charge (`ReservationService` via `IPaymentGateway`).

## Reconciliation (hardened)
Matches ledger on key + BookingId + Amount + TransactionType + Completed; >1 match = ambiguous (manual); 0 match = RequiresReconciliation; `LedgerRecorded` verified against the ledger. Never re-issues a charge.

## Real provider
None implemented. Production fail-closed guard retained (`implementedProviders` empty). Sandbox registered only outside Production.

## Remaining
Live provider + credentials; SQL Server relational concurrency proof.
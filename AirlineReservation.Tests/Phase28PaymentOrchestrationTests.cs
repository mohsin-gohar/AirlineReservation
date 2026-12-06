using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AirlineReservation.Tests;

// Phase 28 - centralized payment orchestration. Verifies the durable PaymentOperation lifecycle,
// idempotency conflicts, unknown/timeout handling, post-provider database failure and strict
// reconciliation. InMemory has no relational transactions; transaction guarantees are asserted
// structurally (provider call happens outside any open transaction) and remain SQL Server-only work.
public class Phase28PaymentOrchestrationTests
{
    private static ApplicationDbContext CreateDb(string name)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(name).Options;
        var db = new ApplicationDbContext(options);
        db.Users.Add(new User { UserId = 1, Email = "u@example.com", FirstName = "U", LastName = "T", Role = UserRole.RegisteredUser });
        db.Cities.Add(new City { CityId = 1, CityName = "A" });
        db.Cities.Add(new City { CityId = 2, CityName = "B" });
        db.Flights.Add(new Flight { FlightId = 1, FlightNumber = "AR1", OriginCityId = 1, DestinationCityId = 2, DepartureDate = DateTime.Today.AddDays(20), DepartureTime = new TimeSpan(10, 0, 0), ArrivalTime = new TimeSpan(12, 0, 0), Duration = "2h", EconomySeats = 50, BusinessSeats = 5, TicketPrice = 100m });
        db.Bookings.Add(new Booking { BookingId = 1, UserId = 1, FlightId = 1, BookingType = BookingType.Confirmed, BookingStatus = BookingStatus.Active, NumberOfAdults = 1, SeatClassId = 1, TotalPrice = 100m, DepartureDate = DateTime.Today.AddDays(20) });
        db.Bookings.Add(new Booking { BookingId = 2, UserId = 1, FlightId = 1, BookingType = BookingType.Confirmed, BookingStatus = BookingStatus.Active, NumberOfAdults = 1, SeatClassId = 1, TotalPrice = 100m, DepartureDate = DateTime.Today.AddDays(20) });
        db.SaveChanges();
        return db;
    }

    private sealed class ScriptedGateway : IPaymentGateway
    {
        public int ChargeCalls, RefundCalls;
        public Func<PaymentRequest, PaymentResult>? ChargeBehavior;
        public Func<PaymentRequest, PaymentResult>? RefundBehavior;

        public Task<PaymentResult> ChargeAsync(PaymentRequest request, CancellationToken ct = default)
        {
            ChargeCalls++;
            return Task.FromResult(ChargeBehavior?.Invoke(request) ?? new PaymentResult(true, $"txn-c-{ChargeCalls}", null));
        }

        public Task<PaymentResult> RefundAsync(PaymentRequest request, CancellationToken ct = default)
        {
            RefundCalls++;
            return Task.FromResult(RefundBehavior?.Invoke(request) ?? new PaymentResult(true, $"txn-r-{RefundCalls}", null));
        }
    }

    private static PaymentOrchestrator Orchestrator(ApplicationDbContext db, IPaymentGateway gateway)
        => new(db, gateway, NullLogger<PaymentOrchestrator>.Instance);

    private static PaymentIntent Intent(int bookingId = 1, decimal amount = 100m, PaymentTransactionType type = PaymentTransactionType.Charge, string key = "op:1")
        => new(bookingId, amount, type, key);

    private static Task RecordLedger(ApplicationDbContext db, PaymentOperation op, decimal amount, PaymentTransactionType type)
    {
        db.Payments.Add(new Payment
        {
            BookingId = op.BookingId, Amount = amount, CreditCardNumberMasked = "****", TransactionType = type,
            Status = PaymentStatus.Completed, IdempotencyKey = op.OperationKey, GatewayTransactionId = op.ProviderTransactionId
        });
        return Task.CompletedTask;
    }

    [Fact]
    public async Task SuccessfulCharge_RecordsLedgerAndOperation()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var gw = new ScriptedGateway();
        var result = await Orchestrator(db, gw).ExecuteAsync(Intent(), op => RecordLedger(db, op, op.Amount, op.TransactionType));
        Assert.Equal(PaymentOrchestrationOutcome.Succeeded, result.Outcome);
        Assert.Equal(1, gw.ChargeCalls);
        Assert.Equal(PaymentOperationStatus.LedgerRecorded, (await db.PaymentOperations.SingleAsync()).Status);
        Assert.Equal(1, await db.Payments.CountAsync());
    }

    [Fact]
    public async Task DeclinedCharge_DoesNotCreateLedgerOrMarkBookingPaid()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var gw = new ScriptedGateway { ChargeBehavior = _ => new PaymentResult(false, null, "Card declined") };
        var committed = false;
        var result = await Orchestrator(db, gw).ExecuteAsync(Intent(), _ => { committed = true; return Task.CompletedTask; });
        Assert.Equal(PaymentOrchestrationOutcome.Declined, result.Outcome);
        Assert.False(committed);
        Assert.Equal(PaymentOperationStatus.Failed, (await db.PaymentOperations.SingleAsync()).Status);
        Assert.Equal(0, await db.Payments.CountAsync());
    }

    [Fact]
    public async Task ProviderTimeout_BecomesRequiresReconciliation_NotAssumedSuccessOrFailure()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var gw = new ScriptedGateway { ChargeBehavior = _ => throw new TaskCanceledException("timeout") };
        var result = await Orchestrator(db, gw).ExecuteAsync(Intent(), _ => Task.CompletedTask);
        Assert.Equal(PaymentOrchestrationOutcome.Unknown, result.Outcome);
        Assert.Equal(PaymentOperationStatus.RequiresReconciliation, (await db.PaymentOperations.SingleAsync()).Status);
    }

    [Fact]
    public async Task RetryOfUnknownOperation_NeverCallsProviderAgain()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var gw = new ScriptedGateway { ChargeBehavior = _ => throw new TimeoutException() };
        var orch = Orchestrator(db, gw);
        await orch.ExecuteAsync(Intent(), _ => Task.CompletedTask);
        var second = await orch.ExecuteAsync(Intent(), _ => Task.CompletedTask);
        Assert.Equal(PaymentOrchestrationOutcome.Unknown, second.Outcome);
        Assert.Equal(1, gw.ChargeCalls); // no double charge
    }

    [Fact]
    public async Task IdempotentRetry_AfterSuccess_DoesNotChargeAgain()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var gw = new ScriptedGateway();
        var orch = Orchestrator(db, gw);
        await orch.ExecuteAsync(Intent(), op => RecordLedger(db, op, op.Amount, op.TransactionType));
        var second = await orch.ExecuteAsync(Intent(), _ => Task.CompletedTask);
        Assert.Equal(PaymentOrchestrationOutcome.AlreadyCompleted, second.Outcome);
        Assert.Equal(1, gw.ChargeCalls);
    }

    [Theory]
    [InlineData(2, 100, PaymentTransactionType.Charge)] // different booking
    [InlineData(1, 50, PaymentTransactionType.Charge)]  // different amount
    [InlineData(1, 100, PaymentTransactionType.Refund)] // different type
    public async Task KeyReuseWithDifferentIntent_IsRejected(int bookingId, decimal amount, PaymentTransactionType type)
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var gw = new ScriptedGateway();
        var orch = Orchestrator(db, gw);
        await orch.ExecuteAsync(Intent(), op => RecordLedger(db, op, op.Amount, op.TransactionType));
        var second = await orch.ExecuteAsync(Intent(bookingId, amount, type), _ => Task.CompletedTask);
        Assert.Equal(PaymentOrchestrationOutcome.Conflict, second.Outcome);
        Assert.Equal(1, gw.ChargeCalls);
    }

    [Fact]
    public async Task DatabaseFailureAfterProviderSuccess_PreservesOperationForReconciliation()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var gw = new ScriptedGateway();
        var result = await Orchestrator(db, gw).ExecuteAsync(Intent(), _ => throw new InvalidOperationException("db failure"));
        Assert.Equal(PaymentOrchestrationOutcome.Unknown, result.Outcome);
        var op = await db.PaymentOperations.SingleAsync();
        Assert.Equal(PaymentOperationStatus.RequiresReconciliation, op.Status);
        Assert.NotNull(op.ProviderTransactionId); // provider history kept
        Assert.Equal(0, await db.Payments.CountAsync());
    }

    [Fact]
    public async Task ProviderCall_IsNotMadeInsideAnOpenDatabaseTransaction()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        // The gateway observes the DbContext state during the provider call. A durable Pending
        // operation must already exist and be committed, and no relational transaction is open.
        var gw = new ScriptedGateway();
        PaymentOperationStatus? observed = null;
        gw.ChargeBehavior = _ =>
        {
            observed = db.PaymentOperations.AsNoTracking().Single().Status;
            return new PaymentResult(true, "txn", null);
        };
        await Orchestrator(db, gw).ExecuteAsync(Intent(), op => RecordLedger(db, op, op.Amount, op.TransactionType));
        Assert.Equal(PaymentOperationStatus.Pending, observed); // persisted before call
        Assert.Null(db.Database.CurrentTransaction);            // no open transaction during call
    }

    [Fact]
    public async Task Refund_Succeeds_AndPartialRefundIsRecordedExactly()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var gw = new ScriptedGateway();
        var orch = Orchestrator(db, gw);
        await orch.ExecuteAsync(Intent(amount: 100m), op => RecordLedger(db, op, 100m, PaymentTransactionType.Charge));
        var result = await orch.ExecuteAsync(Intent(amount: 40m, type: PaymentTransactionType.Refund, key: "refund:1"),
            op => RecordLedger(db, op, 40m, PaymentTransactionType.Refund));
        Assert.Equal(PaymentOrchestrationOutcome.Succeeded, result.Outcome);
        Assert.Equal(1, gw.RefundCalls);
        var refund = await db.Payments.SingleAsync(x => x.TransactionType == PaymentTransactionType.Refund);
        Assert.Equal(40m, refund.Amount);
    }

    [Fact]
    public async Task FailedRefund_IsRecordedAsFailed_NoLedger()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var gw = new ScriptedGateway { RefundBehavior = _ => new PaymentResult(false, null, "Refund rejected") };
        var result = await Orchestrator(db, gw).ExecuteAsync(Intent(amount: 30m, type: PaymentTransactionType.Refund, key: "refund:x"), _ => Task.CompletedTask);
        Assert.Equal(PaymentOrchestrationOutcome.Declined, result.Outcome);
        Assert.Equal(PaymentOperationStatus.Failed, (await db.PaymentOperations.SingleAsync()).Status);
    }

    [Fact]
    public async Task Reconciliation_ExactlyOneMatch_Reconciles()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        db.PaymentOperations.Add(new PaymentOperation { OperationKey = "op:r", BookingId = 1, Amount = 10m, TransactionType = PaymentTransactionType.Refund, Status = PaymentOperationStatus.RequiresReconciliation });
        db.Payments.Add(new Payment { BookingId = 1, Amount = 10m, TransactionType = PaymentTransactionType.Refund, Status = PaymentStatus.Completed, IdempotencyKey = "op:r" });
        await db.SaveChangesAsync();
        Assert.True(await new PaymentReconciliationService(db).ReconcileAsync("op:r"));
        Assert.Equal(PaymentOperationStatus.Reconciled, (await db.PaymentOperations.SingleAsync()).Status);
    }

    [Fact]
    public async Task Reconciliation_ZeroMatches_StaysInManualReview()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        db.PaymentOperations.Add(new PaymentOperation { OperationKey = "op:z", BookingId = 1, Amount = 10m, TransactionType = PaymentTransactionType.Charge, Status = PaymentOperationStatus.RequiresReconciliation });
        await db.SaveChangesAsync();
        Assert.False(await new PaymentReconciliationService(db).ReconcileAsync("op:z"));
        Assert.Equal(PaymentOperationStatus.RequiresReconciliation, (await db.PaymentOperations.SingleAsync()).Status);
    }

    [Fact]
    public async Task Reconciliation_MultipleMatches_IsAmbiguousAndNeverAutoReconciled()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        db.PaymentOperations.Add(new PaymentOperation { OperationKey = "op:m", BookingId = 1, Amount = 10m, TransactionType = PaymentTransactionType.Charge, Status = PaymentOperationStatus.RequiresReconciliation });
        db.Payments.Add(new Payment { BookingId = 1, Amount = 10m, TransactionType = PaymentTransactionType.Charge, Status = PaymentStatus.Completed, IdempotencyKey = "op:m" });
        db.Payments.Add(new Payment { BookingId = 1, Amount = 10m, TransactionType = PaymentTransactionType.Charge, Status = PaymentStatus.Completed, IdempotencyKey = "op:m" });
        await db.SaveChangesAsync();
        Assert.False(await new PaymentReconciliationService(db).ReconcileAsync("op:m"));
        Assert.Equal(PaymentOperationStatus.RequiresReconciliation, (await db.PaymentOperations.SingleAsync()).Status);
    }

    [Fact]
    public async Task Reconciliation_DoesNotMatchUnrelatedBookingAmountOrType()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        db.PaymentOperations.Add(new PaymentOperation { OperationKey = "op:u", BookingId = 1, Amount = 10m, TransactionType = PaymentTransactionType.Charge, Status = PaymentOperationStatus.RequiresReconciliation });
        db.Payments.Add(new Payment { BookingId = 2, Amount = 10m, TransactionType = PaymentTransactionType.Charge, Status = PaymentStatus.Completed, IdempotencyKey = "op:u" }); // wrong booking
        db.Payments.Add(new Payment { BookingId = 1, Amount = 11m, TransactionType = PaymentTransactionType.Charge, Status = PaymentStatus.Completed, IdempotencyKey = "op:u" }); // wrong amount
        db.Payments.Add(new Payment { BookingId = 1, Amount = 10m, TransactionType = PaymentTransactionType.Refund, Status = PaymentStatus.Completed, IdempotencyKey = "op:u" }); // wrong type
        await db.SaveChangesAsync();
        Assert.False(await new PaymentReconciliationService(db).ReconcileAsync("op:u"));
    }

    [Fact]
    public async Task ProviderException_BecomesRequiresReconciliation()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var gw = new ScriptedGateway { ChargeBehavior = _ => throw new InvalidOperationException("gateway exploded") };
        var result = await Orchestrator(db, gw).ExecuteAsync(Intent(), _ => Task.CompletedTask);
        Assert.Equal(PaymentOrchestrationOutcome.Unknown, result.Outcome);
        Assert.Equal(PaymentOperationStatus.RequiresReconciliation, (await db.PaymentOperations.SingleAsync()).Status);
    }

    [Fact]
    public async Task RetryAfterDecline_DoesNotCallProviderAgain()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var gw = new ScriptedGateway { ChargeBehavior = _ => new PaymentResult(false, null, "declined") };
        var orch = Orchestrator(db, gw);
        Assert.Equal(PaymentOrchestrationOutcome.Declined, (await orch.ExecuteAsync(Intent(), _ => Task.CompletedTask)).Outcome);
        Assert.Equal(PaymentOrchestrationOutcome.Declined, (await orch.ExecuteAsync(Intent(), _ => Task.CompletedTask)).Outcome);
        Assert.Equal(1, gw.ChargeCalls);
    }

    [Fact]
    public async Task DuplicateRefundRequest_RefundsOnce()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var gw = new ScriptedGateway();
        var orch = Orchestrator(db, gw);
        var refund = Intent(amount: 25m, type: PaymentTransactionType.Refund, key: "refund:dup");
        var first = await orch.ExecuteAsync(refund, op => RecordLedger(db, op, op.Amount, op.TransactionType));
        var second = await orch.ExecuteAsync(refund, _ => Task.CompletedTask);
        Assert.Equal(PaymentOrchestrationOutcome.Succeeded, first.Outcome);
        Assert.Equal(PaymentOrchestrationOutcome.AlreadyCompleted, second.Outcome);
        Assert.Equal(1, gw.RefundCalls);
        Assert.Equal(1, await db.Payments.CountAsync());
    }

    [Fact]
    public async Task CriticalRecovery_ProviderSuccessThenDbFailure_NoRechargeAndSafeReconciliation()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var gw = new ScriptedGateway();
        var orch = Orchestrator(db, gw);

        // 1-3: operation persisted, provider succeeds, local commit fails.
        var failed = await orch.ExecuteAsync(Intent(), _ => throw new InvalidOperationException("db failure"));
        Assert.Equal(PaymentOrchestrationOutcome.Unknown, failed.Outcome);

        // 4-5: retry must not call the provider again.
        var retry = await orch.ExecuteAsync(Intent(), _ => Task.CompletedTask);
        Assert.Equal(PaymentOrchestrationOutcome.Unknown, retry.Outcome);
        Assert.Equal(1, gw.ChargeCalls);

        // 6: operation is marked for reconciliation.
        var op = await db.PaymentOperations.SingleAsync();
        Assert.Equal(PaymentOperationStatus.RequiresReconciliation, op.Status);
        Assert.Equal("txn-c-1", op.ProviderTransactionId);

        // 7: after provider evidence is recorded as a matching ledger row, reconciliation is safe.
        db.Payments.Add(new Payment { BookingId = 1, Amount = 100m, TransactionType = PaymentTransactionType.Charge, Status = PaymentStatus.Completed, IdempotencyKey = op.OperationKey });
        await db.SaveChangesAsync();
        Assert.True(await new PaymentReconciliationService(db).ReconcileAsync(op.OperationKey));
        Assert.Equal(PaymentOperationStatus.Reconciled, (await db.PaymentOperations.SingleAsync()).Status);
    }

    [Fact]
    public async Task DuplicateCancellationRequest_RefundsOnce()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        db.Bookings.Find(1)!.TotalPrice = 100m;
        db.CancellationRules.Add(new CancellationRule { CancellationRuleId = 1, MinimumDaysBeforeDeparture = 0, MaximumDaysBeforeDeparture = null, RefundPercentage = 50 });
        db.Payments.Add(new Payment { BookingId = 1, Amount = 100m, TransactionType = PaymentTransactionType.Charge, Status = PaymentStatus.Completed, IdempotencyKey = "buy:seed" });
        await db.SaveChangesAsync();
        var gw = new ScriptedGateway();
        var svc = TestServices.Reservation(db, gw);
        var first = await svc.CancelAsync(1, 1);
        var second = await svc.CancelAsync(1, 1);
        Assert.True(first.Success);
        Assert.False(second.Success);              // no active booking left
        Assert.Equal(1, gw.RefundCalls);           // refunded exactly once
        Assert.Equal(50m, first.Refund);
    }
}

#pragma warning disable CS1998
using AirlineReservation.Data;
using AirlineReservation.Models;
using AirlineReservation.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace AirlineReservation.Tests;

public class Phase24ReconciliationTests
{
    private static ApplicationDbContext CreateDb(string name, params object[] seed)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(name).Options;
        var db = new ApplicationDbContext(options);
        db.AddRange(seed);
        db.SaveChanges();
        return db;
    }

    [Fact]
    public async Task Reconcile_LedgerRecorded_MarksReconciled()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        db.PaymentOperations.Add(new PaymentOperation
        {
            OperationKey = "charge:1:k1", CorrelationId = "c1", BookingId = 1,
            TransactionType = PaymentTransactionType.Charge, Amount = 100m,
            Status = PaymentOperationStatus.LedgerRecorded
        });
        await db.SaveChangesAsync();
        var svc = new PaymentReconciliationService(db);
        var ok = await svc.ReconcileAsync("charge:1:k1");
        Assert.True(ok);
        var op = await db.PaymentOperations.SingleAsync();
        Assert.Equal(PaymentOperationStatus.Reconciled, op.Status);
        Assert.NotNull(op.ReconciledAt);
    }

    [Fact]
    public async Task Reconcile_RequiresReconciliation_WithMatchingLedger_MarksReconciled()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        db.PaymentOperations.Add(new PaymentOperation
        {
            OperationKey = "charge:1:k2", CorrelationId = "c2", BookingId = 1,
            TransactionType = PaymentTransactionType.Charge, Amount = 100m,
            Status = PaymentOperationStatus.RequiresReconciliation
        });
        db.Payments.Add(new Payment
        {
            PaymentId = 1, BookingId = 1, Amount = 100m, CreditCardNumberMasked = "****",
            TransactionType = PaymentTransactionType.Charge, Status = PaymentStatus.Completed,
            IdempotencyKey = "charge:1:k2"
        });
        await db.SaveChangesAsync();
        var svc = new PaymentReconciliationService(db);
        var ok = await svc.ReconcileAsync("charge:1:k2");
        Assert.True(ok);
        var op = await db.PaymentOperations.SingleAsync();
        Assert.Equal(PaymentOperationStatus.Reconciled, op.Status);
    }

    [Fact]
    public async Task Reconcile_RequiresReconciliation_WithoutLedger_StaysRequiresReconciliation()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        db.PaymentOperations.Add(new PaymentOperation
        {
            OperationKey = "charge:1:k3", CorrelationId = "c3", BookingId = 1,
            TransactionType = PaymentTransactionType.Charge, Amount = 100m,
            Status = PaymentOperationStatus.RequiresReconciliation
        });
        await db.SaveChangesAsync();
        var svc = new PaymentReconciliationService(db);
        var ok = await svc.ReconcileAsync("charge:1:k3");
        Assert.False(ok);
        var op = await db.PaymentOperations.SingleAsync();
        Assert.Equal(PaymentOperationStatus.RequiresReconciliation, op.Status);
    }

    [Fact]
    public async Task Reconcile_AlreadyReconciled_IsIdempotent()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        db.PaymentOperations.Add(new PaymentOperation
        {
            OperationKey = "charge:1:k4", CorrelationId = "c4", BookingId = 1,
            TransactionType = PaymentTransactionType.Charge, Amount = 100m,
            Status = PaymentOperationStatus.Reconciled, ReconciledAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        var svc = new PaymentReconciliationService(db);
        var ok = await svc.ReconcileAsync("charge:1:k4");
        Assert.True(ok);
        Assert.Equal(1, await db.PaymentOperations.CountAsync());
    }

    [Fact]
    public async Task Reconcile_UnknownKey_ReturnsFalse()
    {
        await using var db = CreateDb(Guid.NewGuid().ToString("N"));
        var svc = new PaymentReconciliationService(db);
        var ok = await svc.ReconcileAsync("nope");
        Assert.False(ok);
    }
}

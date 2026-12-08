using AirlineReservation.Data;
using AirlineReservation.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace AirlineReservation.Tests;

/// <summary>
/// Builds the real ReservationService with the real PaymentOrchestrator wired to the same
/// gateway instance, so tests exercise the production payment path rather than a bypass.
/// </summary>
internal static class TestServices
{
    public static PaymentOrchestrator Orchestrator(ApplicationDbContext db, IPaymentGateway? gateway = null)
        => new(db, gateway ?? new SandboxPaymentGateway(NullLogger<SandboxPaymentGateway>.Instance), NullLogger<PaymentOrchestrator>.Instance);

    public static ReservationService Reservation(ApplicationDbContext db, IPaymentGateway? gateway = null)
        => new(db, Orchestrator(db, gateway), new PromoCodeService(db), new SeatMapService(db));
}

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
    public static ReservationService Reservation(ApplicationDbContext db, IPaymentGateway? gateway = null)
    {
        gateway ??= new SandboxPaymentGateway(NullLogger<SandboxPaymentGateway>.Instance);
        var orchestrator = new PaymentOrchestrator(db, gateway, NullLogger<PaymentOrchestrator>.Instance);
        return new ReservationService(db, orchestrator);
    }
}

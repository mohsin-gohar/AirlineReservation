using AirlineReservation.Models;
using AirlineReservation.Services;
using Xunit;

namespace AirlineReservation.Tests;

public class Phase13RemediationTests
{
    [Fact]
    public void AdjustSeats_ReleasesBusinessCabinNotEconomy()
    {
        var flight = new Flight { EconomySeats = 100, BusinessSeats = 10 };
        // Expired Business hold / cancelled Business booking releases Business seats.
        FareCalculator.AdjustSeats(flight, FareCalculator.BusinessSeatClassId, 3);
        Assert.Equal(10 + 3, flight.BusinessSeats);
        Assert.Equal(100, flight.EconomySeats);
        // Never negative when reserving.
        FareCalculator.AdjustSeats(flight, FareCalculator.BusinessSeatClassId, -100);
        Assert.Equal(0, flight.BusinessSeats); // NOTE: caller must check SeatsAvailable before reserving; this asserts raw adjustment shape
    }

    [Fact]
    public void SeatsAvailable_RespectsCabinAndPreventsOversale()
    {
        var flight = new Flight { EconomySeats = 2, BusinessSeats = 0 };
        Assert.True(FareCalculator.SeatsAvailable(flight, FareCalculator.EconomySeatClassId, 2));
        Assert.False(FareCalculator.SeatsAvailable(flight, FareCalculator.EconomySeatClassId, 3));
        Assert.False(FareCalculator.SeatsAvailable(flight, FareCalculator.BusinessSeatClassId, 1));
    }

    [Fact]
    public void ApplyPricingPolicy_UsesSingleSourceAndAdvanceDiscount()
    {
        var future = DateTime.UtcNow.AddDays(40);
        var near = DateTime.UtcNow.AddDays(5);
        Assert.Equal(90m, FareCalculator.ApplyPricingPolicy(100m, future));
        Assert.Equal(100m, FareCalculator.ApplyPricingPolicy(100m, near));
    }
}

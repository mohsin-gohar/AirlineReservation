# Unit Testing Checklist

> **HISTORICAL** — the 36-test count is a Phase 13 snapshot. Current count is 74 (see `18-Test-Evidence.md`).

Framework: xUnit + EF Core InMemory. Command: `dotnet test AirlineReservation.sln`.

| Area | Test | Status |
|---|---|---|
| Cabin booking | BooksSelectedCabinAndPersistsBookingContext | Pass |
| Cancel after departure | RejectsCancellationAfterDeparture | Pass |
| Refund cap | CapsRefundAtNetAmountCharged | Pass |
| Prior refunds | AccountsForPriorRefundsWhenBoundingRefund | Pass |
| Miles proportional | ReversesMilesInProportionToRefund | Pass |
| Round trip persist | PersistsBothLegsSharesItineraryAndDebitsBothFlights | Pass |
| Round trip invalid | RejectsReturnThatDepartsBeforeOnward | Pass |
| Round trip cancel | RestoresSeatsOnBothLegsAndCancelsBoth | Pass |
| **RT partial refund** | RoundTrip_PartialRefund_IsPercentageOfActualCharge | Pass |
| **RT miles** | RoundTrip_PartialRefund_ReversesMilesProportionalToRefund | Pass |
| **RT zero policy** | RoundTrip_ZeroRefundPolicy_RefundsNothing | Pass |
| **Single-date** | Search_SingleDate_DoesNotLeakNextDayFlights | Pass |
| **Range inclusive** | Search_RangeEndIsInclusive | Pass |
| **Stopover name** | Search_StopoverShowsCityNameNotId | Pass |
| **Serviced cities** | Search_ServicedCitiesUseOnlyScheduledFutureFlights | Pass |
| **Duplicate cities** | Search_DuplicateCityNamesInDifferentRegionsAreAllowed | Pass |
| **Overnight** | Search_OvernightFlightFoundOnDepartureDate | Pass |
| **Masking** | PaymentMask_KeepsOnlyLastFourDigits | Pass |
| **Registration** | Register_PersistsAllProfileFields_MasksPayment_StartsAtZeroMiles | Pass |
| **Connecting reserve** | ConnectingBooking_ReservesAllLegs_PersistsNormalizedLegs_SharesItineraryAndReference | Pass |
| **Connecting cancel** | ConnectingBooking_CancelsAllLegsTogether_AndRestoresEverySeat | Pass |
| **Connecting min-connect** | ConnectingBooking_RejectsTooShortConnection | Pass |
| Search direct | FindsDirectFlightWithAvailableSeats | Pass |
| Search none | ReturnsEmptyWhenNoFlightSchedulesOnDate | Pass |
| Search seats | RequiresSufficientSeatInventory | Pass |
| Search connect | FindsValidConnectingRouteWithStopover | Pass |
| Search min-connect | RejectsInvalidConnectionBelowMinimumConnectionTime | Pass |
| Fare discount | ReturnsConfiguredFareWithAdvancePurchaseDiscount | Pass |
| Nearest city | ResolvesNearestServicedCity | Pass |
| Payment idempotency | (PaymentGatewayTests) | Pass |
| Phase13 remediation | (Phase13RemediationTests) | Pass |

**Total: 36 passed, 0 failed.**
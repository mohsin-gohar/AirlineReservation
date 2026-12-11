using AirlineReservation.Data;
using AirlineReservation.Models;
using Microsoft.EntityFrameworkCore;
using System.Data;
using System.Security.Cryptography;

namespace AirlineReservation.Services;

public class ReservationService(ApplicationDbContext db, PaymentOrchestrator paymentOrchestrator, PromoCodeService promoService, SeatMapService seatMap)
{
    // Serializes reinstatement per booking so concurrent retries cannot double-charge or double-award
    // SkyMiles. In-process only; the DB unique index on Payment.IdempotencyKey is the durable backstop.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, SemaphoreSlim> ReinstatementGates = new();
    public async Task<(bool Success, string Message, Booking? Booking)> CreateAsync(int userId, BookingRequest request, bool block, CancellationToken ct = default)
    {
        // Connecting / multi-leg journey: reserve every leg atomically and persist normalized legs.
        if (request.LegFlightIds is { Count: > 1 })
            return await CreateConnectingAsync(userId, request, block, ct);

        var flight = await db.Flights.SingleOrDefaultAsync(x => x.FlightId == request.FlightId, ct);
        if (flight is null) return (false, "Flight was not found.", null);
        // The outbound leg must be scheduled and bookable — the API calls this service directly, so
        // a future-dated but cancelled/completed flight must be rejected here, not only in the UI.
        if (flight.FlightStatus != FlightStatus.Scheduled) return (false, "This flight is not available for booking.", null);
        var count = request.PassengerCount;
        if (count <= 0) return (false, "At least one passenger is required.", null);
        if (block && flight.Departure <= DateTime.Now.AddDays(14)) return (false, "Tickets cannot be blocked within two weeks of departure.", null);
        if (flight.Departure <= DateTime.Now) return (false, "This flight has already departed.", null);

        // Round-trip: resolve and validate the return leg up-front so both directions are priced and
        // reserved together. A return flight equal to the onward, or one that departs before the
        // onward, is rejected so the itinerary stays chronologically valid.
        Flight? returnFlight = null;
        if (request.ReturnFlightId.HasValue)
        {
            returnFlight = await db.Flights.SingleOrDefaultAsync(x => x.FlightId == request.ReturnFlightId.Value, ct);
            if (returnFlight is null) return (false, "The selected return flight was not found.", null);
            if (returnFlight.FlightId == flight.FlightId) return (false, "The return flight must differ from the onward flight.", null);
            // The return must depart after the onward leg actually ARRIVES (overnight-aware), not merely
            // after it departs — otherwise an impossible same-day return could be accepted.
            if (returnFlight.Departure <= flight.Arrival) return (false, "The return flight must depart after the onward flight arrives.", null);
            // When the traveller supplied a return date, the selected return flight must fall on it.
            if (request.ReturnDate.HasValue && returnFlight.DepartureDate.Date != request.ReturnDate.Value.Date)
                return (false, "The return flight must be on the requested return date.", null);
            // The return leg must be the reverse direction of the onward leg (origin/destination swapped).
            if (returnFlight.OriginCityId != flight.DestinationCityId || returnFlight.DestinationCityId != flight.OriginCityId)
                return (false, "The return flight must depart from the onward destination and arrive at the onward origin.", null);
            if (returnFlight.FlightStatus != FlightStatus.Scheduled) return (false, "The return flight is no longer available.", null);
            if (block && returnFlight.Departure <= DateTime.Now.AddDays(14)) return (false, "The return ticket cannot be blocked within two weeks of its departure.", null);
            if (returnFlight.Departure <= DateTime.Now) return (false, "The return flight has already departed.", null);
        }

        // Normalise the cabin server-side; an unknown id falls back to Economy rather than trusting the client.
        var seatClassId = request.SeatClassId == FareCalculator.BusinessSeatClassId
            ? FareCalculator.BusinessSeatClassId
            : FareCalculator.EconomySeatClassId;
        if (!FareCalculator.SeatsAvailable(flight, seatClassId, count))
            return (false, $"There are not enough available {CabinName(seatClassId)} seats on the onward flight.", null);
        if (returnFlight is not null && !FareCalculator.SeatsAvailable(returnFlight, seatClassId, count))
            return (false, $"There are not enough available {CabinName(seatClassId)} seats on the return flight.", null);
        // Require a name for every traveller on the manifest.
        if (request.Passengers.Count < count) return (false, "Please provide details for every passenger.", null);

        // Reject invalid/taken seats before the provider is ever called.
        var seatPrecheck = await seatMap.ValidateAvailabilityAsync(flight, seatClassId, count, request.SeatNumbers, ct);
        if (!seatPrecheck.Success) return (false, seatPrecheck.Message, null);

        // Price from the same fare source the search page used, so the charged total matches the quote.
        var farePerTraveler = await FareCalculator.GetFareAsync(db, flight, seatClassId, ct);
        var returnFarePerTraveler = returnFlight is not null ? await FareCalculator.GetFareAsync(db, returnFlight, seatClassId, ct) : 0m;
        var total = decimal.Round((farePerTraveler + returnFarePerTraveler) * count, 2);
        // Promo codes are validated and priced server-side. Blocked (unpaid) holds do not consume
        // a promo redemption; the code is applied when the fare is actually purchased.
        var promoValidation = block
            ? PromoValidation.None()
            : await promoService.ValidateAsync(request.PromoCode, userId, total, ct);
        if (!promoValidation.IsValid) return (false, promoValidation.Message, null);
        var promo = promoValidation.Promo;
        var discount = promoValidation.Discount;
        if (discount > 0m) total = decimal.Round(Math.Max(0m, total - discount), 2);
        // Payment is orchestrated: the durable operation is committed before the provider call and
        // the booking/ledger commit happens afterwards in one transaction (never around the provider).
        var paymentKey = $"buy:{request.IdempotencyKey}";
        PaymentOrchestrationResult? payment = null;

        async Task<(bool Success, string Message, Booking? Booking)> PersistAsync(string? providerTransactionId)
        {
            await using var transaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
                : null;
            // Reserve inventory on every leg before persisting so a failure cannot leave seats half-taken.
            FareCalculator.AdjustSeats(flight, seatClassId, -count);
            if (returnFlight is not null) FareCalculator.AdjustSeats(returnFlight, seatClassId, -count);

            var reference = block ? await NewBlockingNumberAsync(ct) : await NewConfirmationNumberAsync(ct);

            // Round-trip: one Itinerary row owns both legs; two Booking rows share it and the reference so
            // the whole journey is confirmed, cancelled and refunded as a single unit.
            Itinerary? itinerary = null;
            if (returnFlight is not null)
            {
                itinerary = new Itinerary
                {
                    UserId = userId,
                    TripType = TripType.RoundTrip,
                    OnwardLegIds = flight.FlightId.ToString(),
                    ReturnLegIds = returnFlight.FlightId.ToString(),
                    Adults = request.NumberOfAdults,
                    Children = request.NumberOfChildren,
                    Seniors = request.NumberOfSeniors,
                    SeatClassId = seatClassId
                };
                db.Itineraries.Add(itinerary);
                // Normalize the round trip into one ItineraryLeg row per direction (sequence 0 = onward,
                // sequence 1 = return) so status/ticket views can render every leg of the journey.
                itinerary.Legs.Add(new ItineraryLeg
                {
                    Itinerary = itinerary,
                    FlightId = flight.FlightId,
                    Sequence = 0,
                    StopoverCity = null
                });
                itinerary.Legs.Add(new ItineraryLeg
                {
                    Itinerary = itinerary,
                    FlightId = returnFlight.FlightId,
                    Sequence = 1,
                    StopoverCity = null
                });
            }

            var booking = new Booking
            {
                UserId = userId,
                FlightId = flight.FlightId,
                Itinerary = itinerary,
                BookingType = block ? BookingType.Blocked : BookingType.Confirmed,
                BlockingNumber = block ? reference : null,
                ConfirmationNumber = block ? null : reference,
                NumberOfAdults = request.NumberOfAdults,
                NumberOfChildren = request.NumberOfChildren,
                NumberOfSeniors = request.NumberOfSeniors,
                SeatClassId = seatClassId,
                TotalPrice = total,
                BookingDate = DateTime.UtcNow,
                DepartureDate = flight.Departure,
                EmergencyContactName = request.EmergencyContactName,
                EmergencyContactPhone = request.EmergencyContactPhone
            };
            foreach (var p in request.Passengers.Take(count)) booking.Passengers.Add(new Passenger { FirstName = p.FirstName.Trim(), LastName = p.LastName.Trim(), PassengerType = p.PassengerType, PassportNumber = p.PassportNumber });
            // Seat selection: requested seats are validated against persisted assignments; omitted
            // seats are auto-allocated. The unique (FlightId, SeatNumber) index is the durable guard.
            var seatBuild = await seatMap.BuildAssignmentsAsync(booking, flight, seatClassId, request.SeatNumbers, ct);
            if (!seatBuild.Success) return (false, seatBuild.Message, null);
            db.SeatAssignments.AddRange(seatBuild.Assignments);
            db.Bookings.Add(booking);
            if (!block)
            {
                if (promo is not null)
                {
                    booking.PromoCode = promo.Code;
                    booking.DiscountAmount = discount;
                    var redemption = await promoService.RedeemAsync(promo, userId, booking, discount, ct);
                    if (!redemption.Success)
                    {
                        if (transaction is not null) await transaction.RollbackAsync(ct);
                        return (false, redemption.Message, null);
                    }
                }
                db.Payments.Add(new Payment
                {
                    Booking = booking,
                    Amount = total,
                    CreditCardNumberMasked = Mask(request.CreditCardNumber),
                    TransactionType = PaymentTransactionType.Charge,
                    Status = PaymentStatus.Completed,
                    IdempotencyKey = paymentKey,
                    GatewayTransactionId = providerTransactionId
                });
                await AddMilesAsync(userId, booking, ct);
                db.Notifications.Add(new Notification { UserId = userId, Booking = booking, Type = NotificationType.ConfirmationNotice, ScheduledSendDate = DateTime.UtcNow });
            }
            else if (flight.Departure > DateTime.Now.AddDays(21))
            {
                db.Notifications.Add(new Notification { UserId = userId, Booking = booking, Type = NotificationType.BlockingReminder, ScheduledSendDate = flight.Departure.ToUniversalTime().AddDays(-21) });
            }

            // The return leg is a second Booking row sharing the itinerary. It carries its own leg fare
            // for reporting but is settled by the single combined charge on the onward booking, and it
            // leaves the reference columns null (the unique reference indexes allow nulls) so the pair
            // is identified by ItineraryId rather than duplicating the primary's reference.
            if (returnFlight is not null)
            {
                var returnBooking = new Booking
                {
                    UserId = userId,
                    FlightId = returnFlight.FlightId,
                    Itinerary = itinerary,
                    BookingType = block ? BookingType.Blocked : BookingType.Confirmed,
                    BlockingNumber = null,
                    ConfirmationNumber = null,
                    NumberOfAdults = request.NumberOfAdults,
                    NumberOfChildren = request.NumberOfChildren,
                    NumberOfSeniors = request.NumberOfSeniors,
                    SeatClassId = seatClassId,
                    TotalPrice = decimal.Round(returnFarePerTraveler * count, 2),
                    BookingDate = DateTime.UtcNow,
                    DepartureDate = returnFlight.Departure,
                    EmergencyContactName = request.EmergencyContactName,
                    EmergencyContactPhone = request.EmergencyContactPhone
                };
                foreach (var p in request.Passengers.Take(count)) returnBooking.Passengers.Add(new Passenger { FirstName = p.FirstName.Trim(), LastName = p.LastName.Trim(), PassengerType = p.PassengerType, PassportNumber = p.PassportNumber });
                db.Bookings.Add(returnBooking);
                // The return leg holds its own concrete seats on the return flight.
                var returnSeatBuild = await seatMap.BuildAssignmentsAsync(returnBooking, returnFlight, seatClassId, null, ct);
                if (!returnSeatBuild.Success) return (false, returnSeatBuild.Message, null);
                db.SeatAssignments.AddRange(returnSeatBuild.Assignments);
            }

            try
            {
                // Single save keeps booking(s) + itinerary + payment + notification + seat decrements atomic.
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                if (transaction is not null) await transaction.RollbackAsync(ct);
                // RowVersion token mismatch — inventory changed while the booking was being placed.
                return (false, "Flight inventory changed while your booking was being placed. Please run a new search and try again.", null);
            }
            catch (DbUpdateException)
            {
                if (transaction is not null) await transaction.RollbackAsync(ct);
                // Unique index guards: a seat or promo redemption was claimed concurrently.
                return (false, "The selected seat or promo code was just taken. Please choose again and retry.", null);
            }
            if (transaction is not null) await transaction.CommitAsync(ct);
            return (true, "Booking created.", booking);
        }

        // A block hold, or a fully-discounted (zero-total) fare, requires no provider charge.
        if (block || total <= 0m)
            return await PersistAsync(null);

        var persisted = default((bool Success, string Message, Booking? Booking));
        payment = await paymentOrchestrator.ExecuteAsync(
            new PaymentIntent(0, total, PaymentTransactionType.Charge, paymentKey, Mask(request.CreditCardNumber)),
            async op =>
            {
                persisted = await PersistAsync(op.ProviderTransactionId);
                if (!persisted.Success || persisted.Booking is null)
                    throw new InvalidOperationException(persisted.Message);
                op.BookingId = persisted.Booking.BookingId;
            }, ct);

        if (payment.Outcome == PaymentOrchestrationOutcome.AlreadyCompleted)
        {
            var existing = await db.Bookings.Include(x => x.Flight)
                .FirstOrDefaultAsync(x => x.UserId == userId && db.Payments.Any(p => p.IdempotencyKey == paymentKey && p.BookingId == x.BookingId), ct);
            return existing is null
                ? (false, "This payment was already completed. Please check My Bookings.", null)
                : (true, "Booking created.", existing);
        }
        if (payment.Outcome == PaymentOrchestrationOutcome.Declined)
            return (false, payment.FailureReason ?? "Payment was declined.", null);
        if (payment.NeedsReconciliation)
            return (false, "Your payment succeeded but the booking could not be recorded; it requires reconciliation. Please contact support.", null);
        if (!payment.Success) return (false, payment.FailureReason ?? "The payment operation could not be started.", null);
        return persisted;
    }

    // Connecting / multi-leg booking: one Itinerary owns ordered ItineraryLeg rows and one Booking
    // per leg; seats are reserved on every leg, the combined fare is charged once, and a single
    // journey reference is issued. Cancellation/confirmation operate on the whole group via ItineraryId.
    private async Task<(bool Success, string Message, Booking? Booking)> CreateConnectingAsync(int userId, BookingRequest request, bool block, CancellationToken ct)
    {
        var legIds = request.LegFlightIds.Distinct().ToList();
        var count = request.PassengerCount;
        if (count <= 0) return (false, "At least one passenger is required.", null);
        // Same journey bound as the search engine; never accept an unbounded leg list from a client.
        if (legIds.Count > FlightSearchService.MaxJourneyLegs)
            return (false, $"A journey can have at most {FlightSearchService.MaxJourneyLegs} legs.", null);

        var flights = new List<Flight>();
        foreach (var id in legIds)
        {
            var f = await db.Flights.SingleOrDefaultAsync(x => x.FlightId == id, ct);
            if (f is null) return (false, "A flight in the connecting journey was not found.", null);
            flights.Add(f);
        }

        // Validate status, departure and chronological connection on every leg.
        for (var i = 0; i < flights.Count; i++)
        {
            var f = flights[i];
            if (f.FlightStatus != FlightStatus.Scheduled) return (false, $"Flight {f.FlightNumber} is not available.", null);
            if (f.Departure <= DateTime.Now) return (false, $"Flight {f.FlightNumber} has already departed.", null);
            if (block && f.Departure <= DateTime.Now.AddDays(14)) return (false, "Tickets cannot be blocked within two weeks of departure.", null);
            if (i > 0)
            {
                var prev = flights[i - 1];
                var prevArrival = prev.Arrival;
                if (f.OriginCityId != prev.DestinationCityId) return (false, "The connecting flights do not share a stopover city.", null);
                if (f.Departure < prevArrival + TimeSpan.FromMinutes(FlightSearchService.MinConnectionMinutes))
                    return (false, $"The connection in {prev.DestinationCity?.CityName ?? "the stopover"} is shorter than the minimum connection time.", null);
            }
        }

        var seatClassId = request.SeatClassId == FareCalculator.BusinessSeatClassId
            ? FareCalculator.BusinessSeatClassId
            : FareCalculator.EconomySeatClassId;

        foreach (var f in flights)
            if (!FareCalculator.SeatsAvailable(f, seatClassId, count))
                return (false, $"There are not enough available {CabinName(seatClassId)} seats on flight {f.FlightNumber}.", null);
        if (request.Passengers.Count < count) return (false, "Please provide details for every passenger.", null);

        // Combined price = sum of every leg's effective fare × travelers.
        var perTraveler = 0m;
        foreach (var f in flights) perTraveler += await FareCalculator.GetFareAsync(db, f, seatClassId, ct);
        var total = decimal.Round(perTraveler * count, 2);
        // Promo codes are validated/priced server-side (purchase only; unpaid holds never redeem).
        var promoValidation = block
            ? PromoValidation.None()
            : await promoService.ValidateAsync(request.PromoCode, userId, total, ct);
        if (!promoValidation.IsValid) return (false, promoValidation.Message, null);
        var promo = promoValidation.Promo;
        var discount = promoValidation.Discount;
        if (discount > 0m) total = decimal.Round(Math.Max(0m, total - discount), 2);

        var paymentKey = $"buy:{request.IdempotencyKey}";

        // Validate seats on every leg before charging; the primary leg honours the explicit choice.
        for (var i = 0; i < flights.Count; i++)
        {
            var seatPrecheck = await seatMap.ValidateAvailabilityAsync(
                flights[i], seatClassId, count, i == 0 ? request.SeatNumbers : null, ct);
            if (!seatPrecheck.Success) return (false, seatPrecheck.Message, null);
        }

        async Task<(bool Success, string Message, Booking? Booking)> PersistConnectingAsync(string? providerTransactionId)
        {
            await using var transaction = db.Database.IsRelational()
                ? await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct)
                : null;
            // Reserve inventory on every leg before persisting.
            foreach (var f in flights) FareCalculator.AdjustSeats(f, seatClassId, -count);
            var reference = block ? await NewBlockingNumberAsync(ct) : await NewConfirmationNumberAsync(ct);

            var itinerary = new Itinerary
            {
                UserId = userId,
                TripType = TripType.OneWay,
                OnwardLegIds = string.Join(",", legIds),
                Adults = request.NumberOfAdults,
                Children = request.NumberOfChildren,
                Seniors = request.NumberOfSeniors,
                SeatClassId = seatClassId
            };
            db.Itineraries.Add(itinerary);

            Booking? primary = null;
            for (var i = 0; i < flights.Count; i++)
            {
                var f = flights[i];
                var legFare = await FareCalculator.GetFareAsync(db, f, seatClassId, ct);
                itinerary.Legs.Add(new ItineraryLeg
                {
                    Itinerary = itinerary,
                    FlightId = f.FlightId,
                    Sequence = i,
                    StopoverCity = i > 0 ? await GetCityNameAsync(f.OriginCityId, ct) : null
                });
                var booking = new Booking
                {
                    UserId = userId,
                    FlightId = f.FlightId,
                    Itinerary = itinerary,
                    BookingType = block ? BookingType.Blocked : BookingType.Confirmed,
                    BlockingNumber = block && i == 0 ? reference : null,
                    ConfirmationNumber = !block && i == 0 ? reference : null,
                    NumberOfAdults = request.NumberOfAdults,
                    NumberOfChildren = request.NumberOfChildren,
                    NumberOfSeniors = request.NumberOfSeniors,
                    SeatClassId = seatClassId,
                    // The primary (first) leg carries the combined journey charge; other legs carry their own
                    // leg fare for reporting. Cancellation always refunds from the actual charge (netCharged).
                    TotalPrice = i == 0 ? total : decimal.Round(legFare * count, 2),
                    BookingDate = DateTime.UtcNow,
                    DepartureDate = f.Departure,
                    EmergencyContactName = request.EmergencyContactName,
                    EmergencyContactPhone = request.EmergencyContactPhone
                };
                foreach (var p in request.Passengers.Take(count))
                    booking.Passengers.Add(new Passenger { FirstName = p.FirstName.Trim(), LastName = p.LastName.Trim(), PassengerType = p.PassengerType, PassportNumber = p.PassportNumber });
                // Seat selection applies to the primary leg; subsequent legs are auto-allocated so a
                // seat chosen on the first flight can never block the rest of the journey.
                var seatBuild = await seatMap.BuildAssignmentsAsync(booking, f, seatClassId, i == 0 ? request.SeatNumbers : null, ct);
                if (!seatBuild.Success) return (false, seatBuild.Message, null);
                db.SeatAssignments.AddRange(seatBuild.Assignments);
                db.Bookings.Add(booking);
                if (i == 0) primary = booking;
            }

            if (!block)
            {
                if (promo is not null)
                {
                    primary!.PromoCode = promo.Code;
                    primary.DiscountAmount = discount;
                    var redemption = await promoService.RedeemAsync(promo, userId, primary, discount, ct);
                    if (!redemption.Success)
                    {
                        if (transaction is not null) await transaction.RollbackAsync(ct);
                        return (false, redemption.Message, null);
                    }
                }
                db.Payments.Add(new Payment
                {
                    Booking = primary!,
                    Amount = total,
                    CreditCardNumberMasked = Mask(request.CreditCardNumber),
                    TransactionType = PaymentTransactionType.Charge,
                    Status = PaymentStatus.Completed,
                    IdempotencyKey = paymentKey,
                    GatewayTransactionId = providerTransactionId
                });
                await AddMilesAsync(userId, primary!, ct);
                db.Notifications.Add(new Notification { UserId = userId, Booking = primary!, Type = NotificationType.ConfirmationNotice, ScheduledSendDate = DateTime.UtcNow });
            }

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                if (transaction is not null) await transaction.RollbackAsync(ct);
                return (false, "Flight inventory changed while your booking was being placed. Please run a new search and try again.", null);
            }
            catch (DbUpdateException)
            {
                if (transaction is not null) await transaction.RollbackAsync(ct);
                return (false, "The selected seat or promo code was just taken. Please choose again and retry.", null);
            }
            if (transaction is not null) await transaction.CommitAsync(ct);
            return (true, "Connecting booking created.", primary);
        }

        if (block || total <= 0m) return await PersistConnectingAsync(null);

        var persisted = default((bool Success, string Message, Booking? Booking));
        var payment = await paymentOrchestrator.ExecuteAsync(
            new PaymentIntent(0, total, PaymentTransactionType.Charge, paymentKey, Mask(request.CreditCardNumber)),
            async op =>
            {
                persisted = await PersistConnectingAsync(op.ProviderTransactionId);
                if (!persisted.Success || persisted.Booking is null) throw new InvalidOperationException(persisted.Message);
                op.BookingId = persisted.Booking.BookingId;
            }, ct);

        if (payment.Outcome == PaymentOrchestrationOutcome.AlreadyCompleted)
        {
            var existing = await db.Bookings.Include(x => x.Flight)
                .FirstOrDefaultAsync(x => x.UserId == userId && db.Payments.Any(p => p.IdempotencyKey == paymentKey && p.BookingId == x.BookingId), ct);
            return existing is null ? (false, "This payment was already completed. Please check My Bookings.", null) : (true, "Connecting booking created.", existing);
        }
        if (payment.Outcome == PaymentOrchestrationOutcome.Declined) return (false, payment.FailureReason ?? "Payment was declined.", null);
        if (payment.NeedsReconciliation) return (false, "Your payment succeeded but the booking could not be recorded; it requires reconciliation. Please contact support.", null);
        if (!payment.Success) return (false, payment.FailureReason ?? "The payment operation could not be started.", null);
        return persisted;
    }

    private async Task<string?> GetCityNameAsync(int cityId, CancellationToken ct)
    {
        var city = await db.Cities.AsNoTracking().FirstOrDefaultAsync(x => x.CityId == cityId, ct);
        return city?.CityName;
    }

    // Reschedules a confirmed, active booking. A grouped itinerary (round trip) is rescheduled as a
    // whole — both directions move atomically with fare difference settled and inventory moved on
    // every leg; a single leg of a group is never moved alone. Connecting (>2 legs) is rejected.
    public async Task<(bool Success, string Message, string? ConfirmationNumber)> RescheduleAsync(
        int userId, int bookingId, int newFlightId, int? returnFlightId, CancellationToken ct = default,
        List<int>? legFlightIds = null)
    {
        var booking = await db.Bookings.Include(x => x.Flight)
            .SingleOrDefaultAsync(x => x.BookingId == bookingId && x.UserId == userId, ct);
        if (booking is null) return (false, "Active booking not found.", null);
        if (booking.BookingType != BookingType.Confirmed) return (false, "Only confirmed tickets can be rescheduled.", null);
        if (booking.BookingStatus != BookingStatus.Active) return (false, "Only active bookings can be rescheduled.", null);

        var newFlight = await db.Flights.SingleOrDefaultAsync(x => x.FlightId == newFlightId, ct);
        if (newFlight is null) return (false, "The new flight was not found.", null);
        if (newFlight.FlightStatus != FlightStatus.Scheduled || newFlight.Departure <= DateTime.Now)
            return (false, "That flight is not available for rescheduling.", null);

        var seatClassId = booking.SeatClassId == FareCalculator.BusinessSeatClassId
            ? FareCalculator.BusinessSeatClassId
            : FareCalculator.EconomySeatClassId;

        if (booking.ItineraryId.HasValue)
        {
            var group = await db.Bookings.Include(x => x.Flight)
                .Where(x => x.ItineraryId == booking.ItineraryId && x.BookingStatus == BookingStatus.Active)
                .OrderBy(x => x.DepartureDate).ToListAsync(ct);
            if (group.Count > 1)
            {
                var itinerary = await db.Itineraries.AsNoTracking().FirstOrDefaultAsync(x => x.ItineraryId == booking.ItineraryId, ct);
                // A 2-leg journey is a round trip only when the itinerary was created as RoundTrip;
                // otherwise it (and any longer connecting journey) is rescheduled leg-for-leg.
                if (group.Count == 2 && itinerary?.TripType == TripType.RoundTrip)
                    return await RescheduleRoundTripAsync(group, newFlight, returnFlightId, seatClassId, ct);
                var replacements = legFlightIds is { Count: > 0 } ? legFlightIds : new List<int> { newFlightId };
                return await RescheduleConnectingAsync(group, replacements, seatClassId, ct);
            }
            // A single-leg itinerary reschedules as an ordinary individual flight.
        }

        return await RescheduleSingleAsync(booking, newFlight, seatClassId, ct);
    }

    private async Task<(bool Success, string Message, string? ConfirmationNumber)> RescheduleSingleAsync(
        Booking booking, Flight newFlight, int seatClassId, CancellationToken ct)
    {
        if (newFlight.FlightId == booking.FlightId) return (false, "Please choose a different flight.", null);
        var count = booking.PassengerCount;
        if (!FareCalculator.SeatsAvailable(newFlight, seatClassId, count)) return (false, "Insufficient seats in your cabin.", null);
        // Re-allocate seats before the payment adjustment so a full cabin rejects the reschedule
        // without charging. Old assignments are released in the same transaction as the move.
        var existingPassengers = await db.Passengers.Where(p => p.BookingId == booking.BookingId).ToListAsync(ct);
        var passengerIds = existingPassengers.Select(p => p.PassengerId).ToList();
        var oldSeats = await db.SeatAssignments.Where(s => passengerIds.Contains(s.PassengerId)).ToListAsync(ct);
        var seatBuild = await seatMap.BuildAssignmentsAsync(booking, newFlight, seatClassId, null, ct, existingPassengers);
        if (!seatBuild.Success) return (false, seatBuild.Message, null);
        var newTotal = decimal.Round(await FareCalculator.GetFareAsync(db, newFlight, seatClassId, ct) * count, 2);
        var delta = newTotal - booking.TotalPrice;
        var key = $"resched:{booking.BookingId}:{newFlight.FlightId}";
        var newRef = $"CNF-{Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12))}";

        void ApplySingle(string? providerTransactionId)
        {
            var oldFlight = booking.Flight;
            FareCalculator.AdjustSeats(oldFlight, seatClassId, count);
            FareCalculator.AdjustSeats(newFlight, seatClassId, -count);
            db.SeatAssignments.RemoveRange(oldSeats);
            db.SeatAssignments.AddRange(seatBuild.Assignments);
            booking.FlightId = newFlight.FlightId;
            booking.Flight = newFlight;
            booking.DepartureDate = newFlight.Departure;
            booking.TotalPrice = newTotal;
            booking.ConfirmationNumber = newRef;
            booking.UpdatedAt = DateTime.UtcNow;
            db.Notifications.Add(new Notification { UserId = booking.UserId, BookingId = booking.BookingId, Type = NotificationType.ScheduleChange, ScheduledSendDate = DateTime.UtcNow });
            if (providerTransactionId is not null)
                db.Payments.Add(new Payment
                {
                    BookingId = booking.BookingId,
                    Amount = Math.Abs(delta),
                    CreditCardNumberMasked = "****",
                    TransactionType = delta > 0m ? PaymentTransactionType.Charge : PaymentTransactionType.Refund,
                    Status = PaymentStatus.Completed,
                    IdempotencyKey = key,
                    GatewayTransactionId = providerTransactionId
                });
        }

        if (delta == 0m)
        {
            ApplySingle(null);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return (false, "Flight inventory changed while rescheduling. Please retry.", null); }
            return (true, "Booking rescheduled.", newRef);
        }

        var outcome = await paymentOrchestrator.ExecuteAsync(
            new PaymentIntent(booking.BookingId, Math.Abs(delta),
                delta > 0m ? PaymentTransactionType.Charge : PaymentTransactionType.Refund, key),
            op => { ApplySingle(op.ProviderTransactionId); return Task.CompletedTask; }, ct);

        if (outcome.Outcome == PaymentOrchestrationOutcome.Declined)
            return (false, outcome.FailureReason ?? "Payment adjustment failed.", null);
        if (outcome.NeedsReconciliation)
            return (false, "The fare adjustment succeeded but the reschedule could not be recorded; it requires reconciliation.", null);
        if (!outcome.Success) return (false, outcome.FailureReason ?? "Payment adjustment failed.", null);
        return (true, "Booking rescheduled.", newRef);
    }

    /// <summary>
    /// Reschedules an N-leg connecting itinerary. The replacement list must contain exactly one new
    /// scheduled flight per existing leg, in order. Every leg is re-validated (route chaining,
    /// connection time, chronology, inventory), then inventory/seats/fare for the WHOLE journey are
    /// moved atomically and only the fare difference is charged or refunded.
    /// </summary>
    private async Task<(bool Success, string Message, string? ConfirmationNumber)> RescheduleConnectingAsync(
        List<Booking> group, List<int> newLegFlightIds, int seatClassId, CancellationToken ct)
    {
        var legCount = group.Count;
        var primary = group[0];
        var count = primary.PassengerCount;

        if (newLegFlightIds.Count != legCount)
            return (false, $"This {legCount}-leg connecting itinerary needs a replacement flight for every leg.", null);
        if (newLegFlightIds.Distinct().Count() != newLegFlightIds.Count)
            return (false, "Choose a different flight for each leg.", null);

        var currentLegIds = group.Select(b => b.FlightId).ToHashSet();
        if (newLegFlightIds.Any(id => currentLegIds.Contains(id)))
            return (false, "One or more replacement legs match flights already on this journey; choose new flights.", null);

        var newFlights = new List<Flight>();
        foreach (var id in newLegFlightIds)
        {
            var f = await db.Flights.SingleOrDefaultAsync(x => x.FlightId == id, ct);
            if (f is null) return (false, "A replacement flight in the connecting journey was not found.", null);
            if (f.FlightStatus != FlightStatus.Scheduled || f.Departure <= DateTime.Now)
                return (false, $"Flight {f.FlightNumber} is not available for rescheduling.", null);
            newFlights.Add(f);
        }

        // Chronological connection + route integrity on the NEW itinerary.
        for (var i = 0; i < newFlights.Count; i++)
        {
            var f = newFlights[i];
            if (i > 0)
            {
                var prev = newFlights[i - 1];
                if (f.OriginCityId != prev.DestinationCityId)
                    return (false, "The replacement legs do not share a stopover city.", null);
                if (f.Departure < prev.Arrival + TimeSpan.FromMinutes(FlightSearchService.MinConnectionMinutes))
                    return (false, "The connection between replacement legs is shorter than the minimum connection time.", null);
            }
        }
        var oldFirst = group[0].Flight; var oldLast = group[^1].Flight;
        if (newFlights[0].OriginCityId != oldFirst.OriginCityId || newFlights[^1].DestinationCityId != oldLast.DestinationCityId)
            return (false, "The replacement journey must keep the original origin and destination.", null);
        if (newFlights[0].Departure <= DateTime.Now) return (false, "The first replacement leg has already departed.", null);

        // Seat + inventory availability on every replacement leg.
        foreach (var f in newFlights)
            if (!FareCalculator.SeatsAvailable(f, seatClassId, count))
                return (false, $"Not enough available seats on flight {f.FlightNumber}.", null);

        // Combined fare across all legs vs currently paid total on the primary leg.
        var perTraveler = 0m;
        foreach (var f in newFlights) perTraveler += await FareCalculator.GetFareAsync(db, f, seatClassId, ct);
        var newTotal = decimal.Round(perTraveler * count, 2);
        var delta = newTotal - primary.TotalPrice;
        var key = $"resched-conn:{primary.BookingId}:{string.Join('-', newLegFlightIds)}";
        var newRef = $"CNF-{Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12))}";
        var itineraryId = primary.ItineraryId;

        // Per-leg fares for reporting on secondary legs.
        var legFares = new List<decimal>();
        foreach (var f in newFlights) legFares.Add(await FareCalculator.GetFareAsync(db, f, seatClassId, ct));

        async Task ApplyConnectingAsync(string? providerTransactionId)
        {
            // Release every old leg's inventory, then reserve every replacement leg.
            foreach (var b in group) FareCalculator.AdjustSeats(b.Flight, seatClassId, count);
            var bookingIds = group.Select(b => b.BookingId).ToList();
            // Seats are keyed by PassengerId; find every seat held by any leg's passengers.
            var passengerIds = await db.Passengers.Where(p => bookingIds.Contains(p.BookingId)).Select(p => p.PassengerId).ToListAsync(ct);
            var seatsToRelease = await db.SeatAssignments.Where(s => passengerIds.Contains(s.PassengerId)).ToListAsync(ct);
            db.SeatAssignments.RemoveRange(seatsToRelease);

            var allPassengers = await db.Passengers.Where(p => bookingIds.Contains(p.BookingId)).ToListAsync(ct);
            for (var i = 0; i < group.Count; i++)
            {
                var b = group[i];
                var f = newFlights[i];
                FareCalculator.AdjustSeats(f, seatClassId, -count);
                b.FlightId = f.FlightId; b.Flight = f; b.DepartureDate = f.Departure; b.UpdatedAt = DateTime.UtcNow;
                b.TotalPrice = i == 0 ? newTotal : decimal.Round(legFares[i] * count, 2);
                if (i == 0) b.ConfirmationNumber = newRef;

                var legPassengers = allPassengers.Where(p => p.BookingId == b.BookingId).ToList();
                var seatBuild = await seatMap.BuildAssignmentsAsync(b, f, seatClassId, null, ct, legPassengers, passengerIds);
                if (seatBuild.Success) db.SeatAssignments.AddRange(seatBuild.Assignments);
            }

            // Re-sync normalized itinerary legs + leg-id strings + stopover cities.
            if (itineraryId is int id)
            {
                var itinerary = await db.Itineraries.Include(x => x.Legs).FirstOrDefaultAsync(x => x.ItineraryId == id, ct);
                if (itinerary is not null)
                {
                    itinerary.TripType = TripType.OneWay;
                    itinerary.OnwardLegIds = string.Join(",", newLegFlightIds);
                    itinerary.ReturnLegIds = null;
                    // Rebuild ordered leg rows to match the replacement flights.
                    var stale = itinerary.Legs.ToList();
                    db.ItineraryLegs.RemoveRange(stale);
                    for (var i = 0; i < newFlights.Count; i++)
                    {
                        itinerary.Legs.Add(new ItineraryLeg
                        {
                            Itinerary = itinerary,
                            FlightId = newFlights[i].FlightId,
                            Sequence = i,
                            StopoverCity = i > 0 ? await GetCityNameAsync(newFlights[i - 1].DestinationCityId, ct) : null
                        });
                    }
                }
            }

            if (providerTransactionId is not null)
                db.Payments.Add(new Payment
                {
                    BookingId = primary.BookingId,
                    Amount = Math.Abs(delta),
                    CreditCardNumberMasked = "****",
                    TransactionType = delta > 0m ? PaymentTransactionType.Charge : PaymentTransactionType.Refund,
                    Status = PaymentStatus.Completed,
                    IdempotencyKey = key,
                    GatewayTransactionId = providerTransactionId
                });
            db.Notifications.Add(new Notification { UserId = primary.UserId, BookingId = primary.BookingId, Type = NotificationType.ScheduleChange, ScheduledSendDate = DateTime.UtcNow });
        }

        if (delta == 0m)
        {
            await ApplyConnectingAsync(null);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return (false, "Flight inventory changed while rescheduling. Please retry.", null); }
            catch (DbUpdateException) { return (false, "A replacement seat was just taken. Please retry.", null); }
            return (true, "Connecting itinerary rescheduled.", newRef);
        }

        var outcome = await paymentOrchestrator.ExecuteAsync(
            new PaymentIntent(primary.BookingId, Math.Abs(delta),
                delta > 0m ? PaymentTransactionType.Charge : PaymentTransactionType.Refund, key),
            async op => await ApplyConnectingAsync(op.ProviderTransactionId), ct);

        if (outcome.Outcome == PaymentOrchestrationOutcome.Declined)
            return (false, outcome.FailureReason ?? "Payment adjustment failed.", null);
        if (outcome.NeedsReconciliation)
            return (false, "The fare adjustment succeeded but the reschedule could not be recorded; it requires reconciliation.", null);
        if (!outcome.Success) return (false, outcome.FailureReason ?? "Payment adjustment failed.", null);
        return (true, "Connecting itinerary rescheduled.", newRef);
    }

    private async Task<(bool Success, string Message, string? ConfirmationNumber)> RescheduleRoundTripAsync(
        List<Booking> group, Flight newOnward, int? returnFlightId, int seatClassId, CancellationToken ct)
    {
        if (!returnFlightId.HasValue) return (false, "Please choose a new return flight to reschedule the round trip.", null);
        var newReturn = await db.Flights.SingleOrDefaultAsync(x => x.FlightId == returnFlightId, ct);
        if (newReturn is null || newReturn.FlightStatus != FlightStatus.Scheduled || newReturn.Departure <= DateTime.Now)
            return (false, "The new return flight is not available.", null);
        if (newOnward.FlightId == newReturn.FlightId) return (false, "Onward and return must be different flights.", null);
        // The new return must be the reverse route of the NEW onward and depart after it arrives.
        if (newReturn.OriginCityId != newOnward.DestinationCityId || newReturn.DestinationCityId != newOnward.OriginCityId)
            return (false, "The new return flight must depart from the new onward destination and arrive at the new onward origin.", null);
        if (newReturn.Departure <= newOnward.Arrival) return (false, "The return flight must depart after the onward flight arrives.", null);

        var onward = group[0];
        var ret = group[1];
        var count = onward.PassengerCount;
        if (ret.PassengerCount != count) return (false, "Inconsistent passenger count across the itinerary.", null);
        if (!FareCalculator.SeatsAvailable(newOnward, seatClassId, count)) return (false, "Insufficient seats on the new onward flight.", null);
        if (!FareCalculator.SeatsAvailable(newReturn, seatClassId, count)) return (false, "Insufficient seats on the new return flight.", null);

        var newOnwardFare = await FareCalculator.GetFareAsync(db, newOnward, seatClassId, ct);
        var newReturnFare = await FareCalculator.GetFareAsync(db, newReturn, seatClassId, ct);
        var newTotal = decimal.Round((newOnwardFare + newReturnFare) * count, 2);
        var delta = newTotal - onward.TotalPrice; // primary leg carries the combined charge
        var key = $"resched:{onward.BookingId}:{newOnward.FlightId}:{newReturn.FlightId}";
        var newRef = $"CNF-{Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(12))}";
        var itineraryId = onward.ItineraryId;

        async Task ApplyRoundTripAsync(string? providerTransactionId)
        {
            // Release the old cabin on both legs, then reserve the new cabin on both legs.
            FareCalculator.AdjustSeats(onward.Flight, seatClassId, count);
            FareCalculator.AdjustSeats(ret.Flight, seatClassId, count);
            FareCalculator.AdjustSeats(newOnward, seatClassId, -count);
            FareCalculator.AdjustSeats(newReturn, seatClassId, -count);

            // Move concrete per-passenger seat assignments along with the inventory. Seats held by
            // this journey are excluded from "occupied" so re-allocation can reuse its own releases
            // (and correctly handle swaps between the two legs).
            var onwardPassengers = await db.Passengers.Where(p => p.BookingId == onward.BookingId).ToListAsync(ct);
            var returnPassengers = await db.Passengers.Where(p => p.BookingId == ret.BookingId).ToListAsync(ct);
            var passengerIds = onwardPassengers.Select(p => p.PassengerId).Concat(returnPassengers.Select(p => p.PassengerId)).Distinct().ToList();
            var oldSeats = await db.SeatAssignments.Where(s => passengerIds.Contains(s.PassengerId)).ToListAsync(ct);
            db.SeatAssignments.RemoveRange(oldSeats);

            var onwardSeatBuild = await seatMap.BuildAssignmentsAsync(onward, newOnward, seatClassId, null, ct, onwardPassengers, passengerIds);
            if (onwardSeatBuild.Success) db.SeatAssignments.AddRange(onwardSeatBuild.Assignments);
            var returnSeatBuild = await seatMap.BuildAssignmentsAsync(ret, newReturn, seatClassId, null, ct, returnPassengers, passengerIds);
            if (returnSeatBuild.Success) db.SeatAssignments.AddRange(returnSeatBuild.Assignments);

            onward.FlightId = newOnward.FlightId; onward.Flight = newOnward; onward.DepartureDate = newOnward.Departure;
            onward.TotalPrice = newTotal; onward.ConfirmationNumber = newRef; onward.UpdatedAt = DateTime.UtcNow;
            ret.FlightId = newReturn.FlightId; ret.Flight = newReturn; ret.DepartureDate = newReturn.Departure;
            ret.TotalPrice = decimal.Round(newReturnFare * count, 2); ret.UpdatedAt = DateTime.UtcNow;
            // Keep the normalized itinerary (leg rows + leg-id strings) in sync so Status, MyBookings,
            // boarding pass and admin views all show the new flights — not the original ones.
            if (itineraryId is int id)
            {
                var itinerary = await db.Itineraries.Include(i => i.Legs).FirstOrDefaultAsync(i => i.ItineraryId == id, ct);
                if (itinerary is not null)
                {
                    itinerary.OnwardLegIds = newOnward.FlightId.ToString();
                    itinerary.ReturnLegIds = newReturn.FlightId.ToString();
                    foreach (var leg in itinerary.Legs)
                    {
                        if (leg.Sequence == 0) leg.FlightId = newOnward.FlightId;
                        else if (leg.Sequence == 1) leg.FlightId = newReturn.FlightId;
                    }
                }
            }
            if (providerTransactionId is not null)
                db.Payments.Add(new Payment
                {
                    BookingId = onward.BookingId,
                    Amount = Math.Abs(delta),
                    CreditCardNumberMasked = "****",
                    TransactionType = delta > 0m ? PaymentTransactionType.Charge : PaymentTransactionType.Refund,
                    Status = PaymentStatus.Completed,
                    IdempotencyKey = key,
                    GatewayTransactionId = providerTransactionId
                });
            db.Notifications.Add(new Notification { UserId = onward.UserId, BookingId = onward.BookingId, Type = NotificationType.ScheduleChange, ScheduledSendDate = DateTime.UtcNow });
        }

        if (delta == 0m)
        {
            await ApplyRoundTripAsync(null);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return (false, "Flight inventory changed while rescheduling. Please retry.", null); }
            return (true, "Round trip rescheduled.", newRef);
        }

        var outcome = await paymentOrchestrator.ExecuteAsync(
            new PaymentIntent(onward.BookingId, Math.Abs(delta),
                delta > 0m ? PaymentTransactionType.Charge : PaymentTransactionType.Refund, key),
            async op => await ApplyRoundTripAsync(op.ProviderTransactionId), ct);

        if (outcome.Outcome == PaymentOrchestrationOutcome.Declined)
            return (false, outcome.FailureReason ?? "Payment adjustment failed.", null);
        if (outcome.NeedsReconciliation)
            return (false, "The fare adjustment succeeded but the reschedule could not be recorded; it requires reconciliation.", null);
        if (!outcome.Success) return (false, outcome.FailureReason ?? "Payment adjustment failed.", null);
        return (true, "Round trip rescheduled.", newRef);
    }

    public async Task<(bool Success, string Message)> ConfirmAsync(int userId, string blockingNumber, CancellationToken ct = default)
    {
        // The reference lives on the primary (onward) leg; a round-trip hold has a second leg linked
        // by ItineraryId. Confirm the whole journey together and keep the reference on the primary only.
        var primary = await db.Bookings.Include(x => x.Flight).Include(x => x.Itinerary)
            .SingleOrDefaultAsync(x => x.UserId == userId && x.BlockingNumber == blockingNumber && x.BookingStatus == BookingStatus.Active, ct);
        if (primary is null || primary.BookingType != BookingType.Blocked) return (false, "Valid blocked booking not found.");
        var group = primary.ItineraryId.HasValue
            ? await db.Bookings.Include(x => x.Flight).Where(x => x.UserId == userId && x.ItineraryId == primary.ItineraryId && x.BookingStatus == BookingStatus.Active).ToListAsync(ct)
            : new List<Booking> { primary };
        if (!group.Contains(primary)) group.Add(primary);
        if (group.Any(x => x.Flight.Departure <= DateTime.Now)) return (false, "A flight in this booking has already departed; the blocked ticket can no longer be confirmed.");
        var chargeKey = $"confirm:{primary.BookingId}";
        var confirmation = await NewConfirmationNumberAsync(ct);
        // Durable operation is committed before the provider call; local changes commit after it.
        var outcome = await paymentOrchestrator.ExecuteAsync(
            new PaymentIntent(primary.BookingId, primary.TotalPrice, PaymentTransactionType.Charge, chargeKey),
            async op =>
            {
                foreach (var b in group)
                {
                    b.BookingType = BookingType.Confirmed;
                    if (b.BookingId == primary.BookingId) b.ConfirmationNumber = confirmation; // reference stays unique on the primary
                    b.UpdatedAt = DateTime.UtcNow;
                }
                db.Payments.Add(new Payment
                {
                    BookingId = primary.BookingId,
                    Amount = primary.TotalPrice,
                    CreditCardNumberMasked = "****",
                    TransactionType = PaymentTransactionType.Charge,
                    Status = PaymentStatus.Completed,
                    IdempotencyKey = chargeKey,
                    GatewayTransactionId = op.ProviderTransactionId
                });
                await AddMilesAsync(userId, primary, ct);
                db.Notifications.Add(new Notification { UserId = userId, BookingId = primary.BookingId, Type = NotificationType.ConfirmationNotice, ScheduledSendDate = DateTime.UtcNow });
            }, ct);
        if (outcome.Outcome == PaymentOrchestrationOutcome.Declined)
            return (false, outcome.FailureReason ?? "Payment was declined; the fare hold is still active.");
        if (outcome.NeedsReconciliation)
            return (false, "Your payment succeeded but the confirmation could not be recorded; it requires reconciliation. Please contact support.");
        if (!outcome.Success) return (false, outcome.FailureReason ?? "The payment operation could not be started.");
        return (true, "Booking confirmed.");
    }

    public async Task<(bool Success, string Message, decimal Refund)> CancelAsync(int userId, int bookingId, string? cancellationOperationKey = null, CancellationToken ct = default)
    {
        var booking = await db.Bookings.Include(x => x.Flight).Include(x => x.Itinerary)
            .SingleOrDefaultAsync(x => x.BookingId == bookingId && x.UserId == userId, ct);
        if (booking is null) return (false, "Active booking not found.", 0);
        // Durable lifecycle operation identity: an explicitly supplied key is honoured for
        // idempotent replay (the same operation must never cancel/refund twice); otherwise a
        // new unique key is derived from the number of prior cancellations of this booking.
        string operationKey;
        if (cancellationOperationKey is not null)
        {
            var existingOp = await db.LifecycleOperations.FirstOrDefaultAsync(x => x.OperationKey == cancellationOperationKey, ct);
            if (existingOp is null) return (false, $"Unknown cancellation operation identity '{cancellationOperationKey}'.", 0);
            if (existingOp.OperationType != LifecycleOperationType.Cancellation || existingOp.BookingId != bookingId)
                return (false, "Operation identity does not match this booking.", 0);
            if (booking.BookingStatus != BookingStatus.Active)
                return (true, "No change.", await OperationRefundAsync(existingOp, ct));
            return (false, "This cancellation operation was already reversed; a new cancellation requires a new operation identity.", 0);
        }
        else
        {
            var seq = await db.LifecycleOperations.CountAsync(x => x.BookingId == bookingId && x.OperationType == LifecycleOperationType.Cancellation, ct);
            operationKey = $"cancel:{bookingId}:{seq + 1}";
        }
        if (booking.BookingStatus != BookingStatus.Active) return (false, "Active booking not found.", 0);
        // Round-trip: cancelling one leg cancels the whole journey — gather every active leg sharing
        // the itinerary so all seats are restored and the single combined charge is refunded once.
        var group = booking.ItineraryId.HasValue
            ? await db.Bookings.Include(x => x.Flight)
                .Where(x => x.UserId == userId && x.ItineraryId == booking.ItineraryId && x.BookingStatus == BookingStatus.Active)
                .ToListAsync(ct)
            : new List<Booking> { booking };
        if (group.Any(x => x.Flight.Departure <= DateTime.Now)) return (false, "A flight in this booking has already departed; it can no longer be cancelled.", 0m);
        // The combined charge lives on the onward (primary) leg; refund is capped at the net amount
        // actually collected across the whole journey, minus anything already refunded.
        var charged = await db.Payments.Where(x => group.Select(g => g.BookingId).Contains(x.BookingId) && x.TransactionType == PaymentTransactionType.Charge && x.Status == PaymentStatus.Completed).SumAsync(x => x.Amount, ct);
        var previouslyRefunded = await db.Payments.Where(x => group.Select(g => g.BookingId).Contains(x.BookingId) && x.TransactionType == PaymentTransactionType.Refund && x.Status == PaymentStatus.Completed).SumAsync(x => x.Amount, ct);
        var netCharged = Math.Max(0m, charged - previouslyRefunded);
        var isConfirmed = group.All(x => x.BookingType == BookingType.Confirmed);
        // Use the earliest departure to pick the governing cancellation rule for the journey.
        var earliestDeparture = group.Min(x => x.Flight.Departure);
        var days = (earliestDeparture - DateTime.Now).TotalDays;
        var rule = await db.CancellationRules.Where(x => days >= x.MinimumDaysBeforeDeparture && (x.MaximumDaysBeforeDeparture == null || days <= x.MaximumDaysBeforeDeparture)).OrderByDescending(x => x.MinimumDaysBeforeDeparture).FirstOrDefaultAsync(ct);
        // Refund is a percentage of the amount ACTUALLY charged for the whole journey (netCharged),
        // never of the sum of the per-leg TotalPrice values. For a round trip the return leg's
        // TotalPrice is already a subset of the single combined charge on the onward leg, so summing
        // the legs would double-count the return fare and over-refund under partial policies.
        // Blocked tickets were never paid for — nothing to refund.
        var refund = isConfirmed
            ? Math.Min(netCharged, netCharged * (rule?.RefundPercentage ?? 0) / 100m)
            : 0m;
        // The charge (and therefore the refund) is recorded against the onward/primary leg.
        // The refund idempotency key is derived from the lifecycle operation identity so
        // repeated cancel/reinstate cycles never reuse a key.
        var primary = group.OrderBy(x => x.Flight.Departure).First();
        var refundKey = $"refund:{operationKey}";
        var cancellationNumber = await NewCancellationNumberAsync(ct);
        var milesToReverse = isConfirmed && refund > 0m && netCharged > 0m
            ? (int)Math.Round(refund, MidpointRounding.AwayFromZero)
            : 0;

        async Task ApplyCancellationAsync(string? providerTransactionId)
        {
            foreach (var b in group)
            {
                b.BookingStatus = BookingStatus.Cancelled;
                if (b.BookingId == primary.BookingId) b.CancellationNumber = cancellationNumber; // unique reference stays on the primary
                b.UpdatedAt = DateTime.UtcNow;
                FareCalculator.AdjustSeats(b.Flight, b.SeatClassId, b.PassengerCount);
                await seatMap.ReleaseForBookingAsync(b.BookingId, ct);
            }
            if (milesToReverse > 0)
                await DeductMilesAsync(userId, primary, milesToReverse, ct);
            // Record the cancellation as a durable lifecycle operation; the exact SkyMiles
            // reversal is stored here so a later reinstatement restores exactly that deduction.
            db.LifecycleOperations.Add(new LifecycleOperation
            {
                OperationKey = operationKey,
                OperationType = LifecycleOperationType.Cancellation,
                BookingId = bookingId,
                MilesReversed = milesToReverse
            });
            // Confirmation of cancellation (and any policy refund) for the customer.
            db.Notifications.Add(new Notification { UserId = userId, BookingId = primary.BookingId, Type = NotificationType.Cancellation, ScheduledSendDate = DateTime.UtcNow });
            // Record the policy refund so admin revenue/refund reports stay accurate.
            if (providerTransactionId is not null)
                db.Payments.Add(new Payment
                {
                    BookingId = primary.BookingId,
                    Amount = refund,
                    CreditCardNumberMasked = "****",
                    TransactionType = PaymentTransactionType.Refund,
                    Status = PaymentStatus.Completed,
                    IdempotencyKey = refundKey,
                    GatewayTransactionId = providerTransactionId
                });
        }

        if (refund == 0m)
        {
            await ApplyCancellationAsync(null);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateConcurrencyException) { return (false, "The flight inventory changed while cancelling this booking. Please retry.", 0m); }
            return (true, "Booking cancelled.", refund);
        }

        var outcome = await paymentOrchestrator.ExecuteAsync(
            new PaymentIntent(primary.BookingId, refund, PaymentTransactionType.Refund, refundKey),
            async op => await ApplyCancellationAsync(op.ProviderTransactionId), ct);

        if (outcome.Outcome == PaymentOrchestrationOutcome.Declined)
            return (false, outcome.FailureReason ?? "Refund failed; the booking was not cancelled.", 0m);
        if (outcome.NeedsReconciliation)
            return (false, "The refund succeeded but the cancellation could not be recorded; it requires reconciliation.", 0m);
        if (!outcome.Success) return (false, outcome.FailureReason ?? "Refund failed; the booking was not cancelled.", 0m);
        return (true, "Booking cancelled.", refund);
    }

    // Authoritative, itinerary-aware administrative status override. Both the MVC and API admin
    // controllers call this so a round-trip / connecting journey is never moved leg-by-leg with
    // divergent inventory, refund or SkyMiles effects. Only Active <-> Cancelled is supported.
    public async Task<(bool Success, string Message, decimal Refund)> OverrideStatusAsync(
        int bookingId, BookingStatus newStatus, string actor, CancellationToken ct = default)
    {
        var booking = await db.Bookings.Include(x => x.Flight).Include(x => x.Itinerary)
            .SingleOrDefaultAsync(x => x.BookingId == bookingId, ct);
        if (booking is null) return (false, "Booking not found.", 0m);
        var old = booking.BookingStatus;
        if (old == newStatus) return (true, "No change.", 0m);

        if (old == BookingStatus.Active && newStatus == BookingStatus.Cancelled)
        {
            // Reuse the authoritative cancellation: group-aware seat release, policy refund and
            // SkyMiles reversal all happen exactly as a customer-initiated cancellation would.
            var cancel = await CancelAsync(booking.UserId, bookingId, null, ct);
            if (!cancel.Success) return (false, cancel.Message, 0m);
            db.Notifications.Add(new Notification
            {
                UserId = booking.UserId,
                BookingId = booking.BookingId,
                Type = NotificationType.ScheduleChange,
                ScheduledSendDate = DateTime.UtcNow,
                LastError = $"Administrative override by {actor}: Active -> Cancelled"
            });
            await db.SaveChangesAsync(ct);
            return (true, $"Booking cancelled by {actor}.", cancel.Refund);
        }

        if (old == BookingStatus.Cancelled && newStatus == BookingStatus.Active)
        {
            // Serialize reinstatement per booking; a concurrent retry must not double-charge or double-award.
            var gate = ReinstatementGates.GetOrAdd(bookingId, _ => new SemaphoreSlim(1, 1));
            await gate.WaitAsync(ct);
            try
            {
                // Re-read status inside the gate: another request may have reinstated it already.
                var fresh = await db.Bookings.AsNoTracking().FirstOrDefaultAsync(x => x.BookingId == bookingId, ct);
                if (fresh is null) return (false, "Booking not found.", 0m);
                if (fresh.BookingStatus == BookingStatus.Active) return (true, "No change.", 0m);

                // Validate the complete journey (legs exist and are scheduled, not departed, group
                // consistent, seat inventory, passenger manifest, cancellation/refund history)
                // before any seat, balance or status change. A rejected reinstatement must not
                // change seats, balances or booking statuses.
                var validation = await ValidateReinstatementAsync(bookingId, ct);
                if (!validation.Success) return (false, validation.Message, 0m);
                var group = validation.Group;
                // The reinstatement must reference the exact cancellation it reverses.
                var cancelOp = validation.CancelOp!;
                // Idempotent: a repeated reinstatement with the same operation identity is a no-op.
                var reinstateKey = $"reinstate:{cancelOp.OperationKey}";
                if (await db.LifecycleOperations.AnyAsync(x => x.OperationKey == reinstateKey, ct))
                    return (true, "No change.", 0m);
                // Group-aware reinstatement: re-reserve inventory on EVERY leg of the journey.
                var primary = group.OrderBy(x => x.Flight.Departure).First();
                // A cancelled journey was already refunded. Reinstating it must re-collect that
                // amount (and re-award exactly the SkyMiles that were reversed by that
                // cancellation) or the booking would be Active with no payment.
                var refunded = validation.Refunded;

                async Task ApplyReinstatementAsync(string? providerTransactionId)
                {
                    foreach (var b in group)
                    {
                        FareCalculator.AdjustSeats(b.Flight, b.SeatClassId, -b.PassengerCount);
                        b.BookingStatus = BookingStatus.Active;
                        b.CancellationNumber = null;
                        b.UpdatedAt = DateTime.UtcNow;
                        // Re-reserve concrete seats released by the cancellation; inventory counts
                        // alone are not enough now that seat assignments are tracked per passenger.
                        var reseated = await seatMap.BuildAssignmentsAsync(b, b.Flight, b.SeatClassId, null, ct);
                        if (reseated.Success) db.SeatAssignments.AddRange(reseated.Assignments);
                    }
                    if (providerTransactionId is not null)
                    {
                        db.Payments.Add(new Payment
                        {
                            BookingId = primary.BookingId,
                            Amount = refunded,
                            CreditCardNumberMasked = "****",
                            TransactionType = PaymentTransactionType.Charge,
                            Status = PaymentStatus.Completed,
                            IdempotencyKey = reinstateKey,
                            GatewayTransactionId = providerTransactionId
                        });
                    }
                    // Record the reinstatement operation, referencing the cancellation it reverses.
                    db.LifecycleOperations.Add(new LifecycleOperation
                    {
                        OperationKey = reinstateKey,
                        OperationType = LifecycleOperationType.Reinstatement,
                        BookingId = bookingId,
                        ReversesOperationId = cancelOp.LifecycleOperationId
                    });
                    // Re-award exactly the SkyMiles that were reversed by that cancellation.
                    if (cancelOp.MilesReversed > 0)
                        await AwardMilesAsync(booking.UserId, primary, cancelOp.MilesReversed, ct);
                    else if (refunded > 0m)
                        await AddMilesAsync(booking.UserId, primary, ct);
                    db.Notifications.Add(new Notification
                    {
                        UserId = booking.UserId,
                        BookingId = booking.BookingId,
                        Type = NotificationType.ScheduleChange,
                        ScheduledSendDate = DateTime.UtcNow,
                        LastError = $"Administrative override by {actor}: Cancelled -> Active"
                    });
                }

                if (refunded == 0m)
                {
                    await ApplyReinstatementAsync(null);
                    try { await db.SaveChangesAsync(ct); }
                    catch (DbUpdateConcurrencyException) { return (false, "Inventory changed while reinstating this booking. Please retry.", 0m); }
                    return (true, $"Booking reinstated by {actor}.", 0m);
                }

                var outcome = await paymentOrchestrator.ExecuteAsync(
                    new PaymentIntent(primary.BookingId, refunded, PaymentTransactionType.Charge, reinstateKey),
                    async op => await ApplyReinstatementAsync(op.ProviderTransactionId), ct);

                if (outcome.Outcome == PaymentOrchestrationOutcome.Declined)
                    return (false, outcome.FailureReason ?? "Reinstatement charge failed; the booking was not reinstated.", 0m);
                if (outcome.NeedsReconciliation)
                    return (false, "The reinstatement charge succeeded but the booking could not be updated; it requires reconciliation.", 0m);
                if (!outcome.Success) return (false, outcome.FailureReason ?? "Reinstatement charge failed; the booking was not reinstated.", 0m);
                return (true, $"Booking reinstated by {actor}.", 0m);
            }
            finally { gate.Release(); }
        }

        return (false, "Unsupported status transition.", 0m);
    }

    // Adjust the SkyMiles balance and keep an auditable transaction entry for the member's history.
    private async Task AddMilesAsync(int userId, Booking booking, CancellationToken ct)
    {
        var u = await db.Users.FindAsync([userId], ct);
        if (u is null) return;
        // 1 mile per currency unit actually earned (consistent with the cancel-side reversal).
        var miles = (int)Math.Round(booking.TotalPrice, MidpointRounding.AwayFromZero);
        u.SkyMiles += miles;
        db.SkyMilesTransactions.Add(new SkyMilesTransaction { UserId = userId, Booking = booking, MilesChange = miles, Reason = "SkyMiles earned for ticket purchase" });
    }
    private async Task AwardMilesAsync(int userId, Booking booking, int miles, CancellationToken ct)
    {
        if (miles <= 0) return;
        var u = await db.Users.FindAsync([userId], ct);
        if (u is null) return;
        u.SkyMiles += miles;
        db.SkyMilesTransactions.Add(new SkyMilesTransaction { UserId = userId, Booking = booking, MilesChange = miles, Reason = "SkyMiles re-awarded on reinstatement" });
    }
    private async Task DeductMilesAsync(int userId, Booking booking, int miles, CancellationToken ct)
    {
        if (miles <= 0) return;
        var u = await db.Users.FindAsync([userId], ct);
        if (u is null) return;
        u.SkyMiles = Math.Max(0, u.SkyMiles - miles);
        db.SkyMilesTransactions.Add(new SkyMilesTransaction { UserId = userId, Booking = booking, MilesChange = -miles, Reason = "SkyMiles reversed on cancellation" });
    }

    // Sum of the completed Refund payments recorded for a lifecycle cancellation operation.
    // The refund payment idempotency key is derived from the cancellation operation key.
    private Task<decimal> OperationRefundAsync(LifecycleOperation op, CancellationToken ct = default) =>
        db.Payments
            .Where(x => x.IdempotencyKey == $"refund:{op.OperationKey}" && x.Status == PaymentStatus.Completed)
            .SumAsync(x => x.Amount, ct);

    // Full reinstatement validation (P1C). Returns the journey group, the cancellation
    // operation that must be reversed, and the exact refund amount to recollect.
    // Any failure must reject the reinstatement without changing seats, balances or statuses.
    private async Task<(bool Success, string Message, List<Booking> Group, LifecycleOperation? CancelOp, decimal Refunded)> ValidateReinstatementAsync(int bookingId, CancellationToken ct)
    {
        var booking = await db.Bookings.Include(x => x.Flight).Include(x => x.Passengers)
            .SingleOrDefaultAsync(x => x.BookingId == bookingId, ct);
        if (booking is null) return (false, "Booking not found.", new List<Booking>(), null, 0m);
        List<Booking> group;
        if (booking.ItineraryId.HasValue)
        {
            // The whole journey group must exist and be cancelled as one unit.
            group = await db.Bookings.Include(x => x.Flight).Include(x => x.Passengers)
                .Where(x => x.ItineraryId == booking.ItineraryId)
                .ToListAsync(ct);
            if (group.Count == 0 || group.Any(x => x.BookingStatus != BookingStatus.Cancelled))
                return (false, "The itinerary journey group is inconsistent.", new List<Booking>(), null, 0m);
            // Cabin assignment and passenger counts must agree across the group.
            var first = group[0];
            if (group.Any(x => x.SeatClassId != first.SeatClassId || x.NumberOfAdults != first.NumberOfAdults || x.NumberOfChildren != first.NumberOfChildren || x.NumberOfSeniors != first.NumberOfSeniors))
                return (false, "The itinerary journey group is inconsistent.", new List<Booking>(), null, 0m);
            // Every normalized leg must exist (one per group booking) in sequence order.
            var legs = await db.ItineraryLegs.Where(l => l.ItineraryId == booking.ItineraryId).OrderBy(l => l.Sequence).ToListAsync(ct);
            if (legs.Count != group.Count)
                return (false, "The itinerary journey legs are incomplete.", new List<Booking>(), null, 0m);
            foreach (var leg in legs)
            {
                var b = group.FirstOrDefault(x => x.FlightId == leg.FlightId);
                if (b is null) return (false, "An itinerary leg does not match a booking in the journey group.", new List<Booking>(), null, 0m);
                if (b.Flight is null || b.Flight.FlightStatus != FlightStatus.Scheduled || b.Flight.Departure <= DateTime.Now)
                    return (false, $"Flight {b.Flight?.FlightNumber ?? leg.FlightId.ToString()} is not available for reinstatement.", new List<Booking>(), null, 0m);
            }
        }
        else
        {
            group = new List<Booking> { booking };
        }
        foreach (var b in group)
        {
            if (b.Flight is null) return (false, "A journey leg was not found.", new List<Booking>(), null, 0m);
            if (b.Flight.FlightStatus != FlightStatus.Scheduled) return (false, $"Flight {b.Flight.FlightNumber} is no longer available.", new List<Booking>(), null, 0m);
            if (b.Flight.Departure <= DateTime.Now) return (false, $"Flight {b.Flight.FlightNumber} has already departed.", new List<Booking>(), null, 0m);
            if (!FareCalculator.SeatsAvailable(b.Flight, b.SeatClassId, b.PassengerCount))
                return (false, $"Not enough seats in the booked cabin on flight {b.Flight.FlightNumber} to reinstate this booking.", new List<Booking>(), null, 0m);
        }
        // The corresponding cancellation/refund history must exist; the exact refund to recollect.
        // When several cancellations exist (cancel → reinstate → cancel again), the reinstatement
        // must reference the latest cancellation, i.e. the one this reinstatement reverses.
        var cancelOp = await db.LifecycleOperations
            .Where(x => x.BookingId == bookingId && x.OperationType == LifecycleOperationType.Cancellation)
            .OrderByDescending(x => x.OperationKey)
            .FirstOrDefaultAsync(ct);
        if (cancelOp is null) return (false, "No cancellation history found for this booking.", new List<Booking>(), null, 0m);
        var refunded = await OperationRefundAsync(cancelOp, ct);
        return (true, string.Empty, group, cancelOp, refunded);
    }

    // Cryptographically-secure, unguessable reference numbers (not predictable 6-digit random); collision-safe retries.
    // e.g. AW-<24 hex> / BLK-<24 hex> / CAN-<24 hex>. References are not treated as authentication (ownership still required).
    private async Task<string> NumberAsync(string prefix, CancellationToken ct)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var candidate = $"{prefix}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(12))}";
            var taken = await db.Bookings.AnyAsync(x => x.ConfirmationNumber == candidate || x.BlockingNumber == candidate || x.CancellationNumber == candidate, ct);
            if (!taken) return candidate;
        }
        return $"{prefix}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}";
    }
    public Task<string> NewConfirmationNumberAsync(CancellationToken ct = default) => NumberAsync("AW", ct);
    public Task<string> NewBlockingNumberAsync(CancellationToken ct = default) => NumberAsync("BLK", ct);
    public Task<string> NewCancellationNumberAsync(CancellationToken ct = default) => NumberAsync("CAN", ct);

    private static string Mask(string? card) => PaymentMask.Mask(card);
    private static string CabinName(int seatClassId) => seatClassId == FareCalculator.BusinessSeatClassId ? "business" : "economy";
}

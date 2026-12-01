using System.Data;
using System.Globalization;
using GhumoOdisha.Application.Bookings.Dtos;
using GhumoOdisha.Application.Auth;
using GhumoOdisha.Application.Common;
using GhumoOdisha.Application.Crm;
using GhumoOdisha.Application.Contact;
using GhumoOdisha.Application.CustomDates;
using GhumoOdisha.Application.Exceptions;
using GhumoOdisha.Application.Legal;
using GhumoOdisha.Application.Notifications;
using GhumoOdisha.Application.Payments;
using GhumoOdisha.Domain.Entities;
using GhumoOdisha.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GhumoOdisha.Application.Bookings;

public class BookingService(
    IGhumoOdishaDbContext db,
    IRazorpayService razorpay,
    IWhatsAppService whatsApp,
    IOptions<OrganizerContactOptions> organizerContactOptions,
    ILogger<BookingService> logger,
    IBookingEmailService? bookingEmails = null,
    IOptions<CustomBookingOptions>? customBookingOptions = null) : IBookingService
{
    private const int CancellationWindowHours = 72;
    private readonly CustomBookingOptions _customBooking = customBookingOptions?.Value ?? new CustomBookingOptions();

    /// <summary>A checkout nobody has paid for is closed this long after it was started (Razorpay is
    /// checked every minute meanwhile, and the customer is reminded at 15 and 30 minutes).</summary>
    public const int UnpaidRequestExpiryMinutes = 60;

    /// <summary>"1 hour" — for messages.</summary>
    public const string UnpaidRequestExpiryLabel = "1 hour";

    /// <summary>Don't expire a request whose Razorpay order was touched this recently — the customer
    /// may be on the payment screen right now.</summary>
    private static readonly TimeSpan PaymentInProgressGrace = TimeSpan.FromMinutes(10);
    private readonly OrganizerContactOptions _organizerContact = organizerContactOptions.Value;

    /// <summary>Cancellation reason the unpaid-request expiry writes — also how My Bookings finds them.</summary>
    public const string UnpaidRequestExpiryReason = $"Not paid within {UnpaidRequestExpiryLabel}";

    /// <summary>
    /// My Bookings: every paid booking, plus open checkouts (shown as "Requested" with a pay button)
    /// and checkouts the unpaid-request expiry cancelled. Ones replaced by a newer request for the
    /// same date stay internal — the newer one is listed instead.
    /// </summary>
    private static readonly System.Linq.Expressions.Expression<Func<Booking, bool>> VisibleInMyBookings = b =>
        b.ConfirmedAt != null || b.BookingStatus == BookingStatus.Confirmed || b.BookingStatus == BookingStatus.Completed
        || b.BookingStatus == BookingStatus.AwaitingPayment || b.BookingStatus == BookingStatus.Pending
        || (b.BookingStatus == BookingStatus.Cancelled && b.CancellationReason == UnpaidRequestExpiryReason);

    /// <summary>
    /// Admin lists: every paid booking, plus open "Requested" checkouts — a customer who reached the
    /// payment page but hasn't paid. They hold no seats and can't be confirmed by the admin; they stay
    /// listed until they're paid or the unpaid-request expiry cancels them, then drop out again.
    /// </summary>
    private static readonly System.Linq.Expressions.Expression<Func<Booking, bool>> VisibleToAdmin = b =>
        b.ConfirmedAt != null || b.BookingStatus == BookingStatus.Confirmed || b.BookingStatus == BookingStatus.Completed
        || b.BookingStatus == BookingStatus.AwaitingPayment || b.BookingStatus == BookingStatus.Pending;
    // ---------- Customer ----------

    public async Task<CreateBookingResult> RequestBookingAsync(int customerId, CreateBookingRequest request, CancellationToken cancellationToken = default)
    {
        if (request.ClientRequestId.HasValue)
        {
            var existingResult = await TryLoadExistingBookingResultAsync(customerId, request.ClientRequestId.Value, cancellationToken);
            if (existingResult is not null)
            {
                return existingResult;
            }
        }

        if (!request.AgreedToTerms)
        {
            throw new ValidationAppException(["You must accept the Terms & Conditions to request a booking."]);
        }

        var trip = await db.Trips.Include(t => t.TripPhotos).FirstOrDefaultAsync(t => t.TripId == request.TripId && t.Status == TripStatus.Active, cancellationToken)
            ?? throw new NotFoundException("Trip not found.");

        var slot = await db.TripDateSlots.FirstOrDefaultAsync(s => s.TripDateSlotId == request.TripDateSlotId && s.TripId == request.TripId, cancellationToken)
            ?? throw new NotFoundException("Date slot not found.");

        SlotBookingRules.EnsureBookable(trip, slot, request.NumberOfSeats);
        if (request.MaleCount is not null || request.FemaleCount is not null)
        {
            if ((request.MaleCount ?? 0) + (request.FemaleCount ?? 0) != request.NumberOfSeats)
            {
                throw new ValidationAppException(["Gents + ladies must add up to the number of seats."]);
            }
        }

        var customer = await db.Customers.FirstOrDefaultAsync(c => c.CustomerId == customerId, cancellationToken)
            ?? throw new NotFoundException("Customer not found.");

        // A customer requesting the same date slot again (e.g. after changing seat count) should
        // leave only the newest request standing — supersede whatever they still had pending for
        // this exact slot rather than piling up duplicate Requested rows an admin would have to sort out.
        var priorRequestsForSlot = await db.Bookings
            .Where(b => b.CustomerId == customerId
                     && b.TripDateSlotId == request.TripDateSlotId
                     && (b.BookingStatus == BookingStatus.AwaitingPayment || b.BookingStatus == BookingStatus.Pending))
            .ToListAsync(cancellationToken);

        PickupPoint? pickupPoint = null;
        if (request.PickupPointId.HasValue)
        {
            pickupPoint = await db.PickupPoints.FirstOrDefaultAsync(
                p => p.PickupPointId == request.PickupPointId.Value && p.TripId == trip.TripId && !p.IsArchived, cancellationToken)
                ?? throw new NotFoundException("Pickup point not found for this trip.");
        }

        var now = DateTime.UtcNow;
        var pricePerPerson = SlotPricing.PricePerPerson(trip, slot, TripCalendar.DateOf(now));
        var totalAmount = pricePerPerson * request.NumberOfSeats;

        var booking = new Booking
        {
            BookingNumber = await BookingNumbers.NextAsync(db, cancellationToken),
            CustomerId = customerId,
            TripId = trip.TripId,
            TripDateSlotId = slot.TripDateSlotId,
            PickupPointId = pickupPoint?.PickupPointId,
            NumberOfSeats = request.NumberOfSeats,
            MaleCount = request.MaleCount,
            FemaleCount = request.FemaleCount,
            AmountPerPerson = pricePerPerson,
            TotalAmount = totalAmount,
            AdvanceAmount = 0,
            RemainingAmount = totalAmount,
            BookingStatus = BookingStatus.AwaitingPayment,
            PaymentStatus = PaymentStatus.Unpaid,
            BookingSource = BookingSource.Website,
            CustomerNotes = request.CustomerNotes,
            ClientRequestId = request.ClientRequestId,
            RequestedAt = now,
            CreatedAt = now,
            UpdatedAt = now
        };

        foreach (var prior in priorRequestsForSlot)
        {
            prior.BookingStatus = BookingStatus.Cancelled;
            prior.CancelledAt = now;
            prior.UpdatedAt = now;
            prior.AdminNotes = AppendNote(prior.AdminNotes, "Cancelled automatically — replaced by a newer request for the same date.");
            BookingTimeline.Add(db, prior, BookingEventType.Cancelled, "Request replaced",
                "Replaced by a newer request for the same date.", BookingTimeline.System, at: now);
        }

        db.Bookings.Add(booking);
        BookingTimeline.Add(db, booking, BookingEventType.Requested, "Booking requested",
            $"{SeatsText(request.NumberOfSeats, request.MaleCount, request.FemaleCount)} for {slot.StartDate:d MMM yyyy} · Total {BookingTimeline.Money(totalAmount)}",
            BookingTimeline.Customer, at: now);

        // Snapshotted verbatim from the canonical text at this exact moment — never re-read later,
        // so a future wording change can never retroactively alter what this customer agreed to.
        db.TermsAcceptances.Add(new TermsAcceptance
        {
            CustomerId = customerId,
            Booking = booking,
            Version = TermsAndConditionsContent.Version,
            Text = TermsAndConditionsContent.Text,
            AcceptedAt = now
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException) when (request.ClientRequestId.HasValue)
        {
            // Lost a race against an identical retry that committed first — return its result instead of erroring.
            var existingResult = await TryLoadExistingBookingResultAsync(customerId, request.ClientRequestId.Value, cancellationToken);
            if (existingResult is not null)
            {
                return existingResult;
            }

            throw;
        }

        // No WhatsApp is sent here — the booking is only Requested, nothing has been paid yet.
        // The first message a customer/organizer gets is on confirmation (NotifyBookingConfirmedAsync),
        // once an advance has actually been paid.
        var message = BuildWhatsAppMessage(booking, trip, customer);
        return new CreateBookingResult(MapToResponse(booking, trip, slot, pickupPoint, isOwner: true, [], []), message);
    }

    /// <summary>
    /// "Choose your own dates": the group picks a start date and a length; the price comes from the
    /// trip's stored group-size bands (never from the browser). Like a fixed-date request it's only
    /// a checkout until the booking amount is paid — and it never takes seats from any departure.
    /// </summary>
    public async Task<CreateBookingResult> RequestCustomBookingAsync(int customerId, CreateCustomBookingRequest request, CancellationToken cancellationToken = default)
    {
        if (request.ClientRequestId.HasValue)
        {
            var existingResult = await TryLoadExistingBookingResultAsync(customerId, request.ClientRequestId.Value, cancellationToken);
            if (existingResult is not null)
            {
                return existingResult;
            }
        }

        if (!request.AgreedToTerms)
        {
            throw new ValidationAppException(["You must accept the Terms & Conditions to request a booking."]);
        }

        if (request.MaleCount < 0 || request.FemaleCount < 0)
        {
            throw new ValidationAppException(["Gents and ladies can't be negative."]);
        }

        var trip = await db.Trips.Include(t => t.TripPhotos).FirstOrDefaultAsync(t => t.TripId == request.TripId && t.Status == TripStatus.Active, cancellationToken)
            ?? throw new NotFoundException("Trip not found.");

        if (trip.BookingState != TripBookingState.Open)
        {
            throw new ConflictException("Online booking is closed for this trip. Please contact us.");
        }

        var (earliest, latest) = CustomDateService.StartDateWindow(_customBooking);
        if (request.StartDate < earliest)
        {
            throw new ValidationAppException([$"Custom dates must start at least {_customBooking.MinLeadDays} days from today — {earliest:d MMM yyyy} or later."]);
        }

        if (request.StartDate > latest)
        {
            throw new ValidationAppException([$"Please pick a start date on or before {latest:d MMM yyyy}."]);
        }

        // Persons = gents + ladies. Priced from "Customize your trip" when the trip has it switched on,
        // otherwise from the stored group-size bands — either way only from what's in the database.
        var persons = request.MaleCount + request.FemaleCount;
        var builder = await CustomTripBuilderService.LoadEnabledAsync(db, trip.TripId, cancellationToken);
        CustomQuote quote;
        BuilderQuote? built = null;
        BuilderChoice? choice = null;
        if (builder is not null)
        {
            if (request.Package is null)
            {
                throw new ValidationAppException(["Please choose your departure, transport, stay and food options."]);
            }

            choice = CustomTripBuilderService.ToChoice(request.Package);
            built = CustomTripBuilderPricing.Quote(builder.Settings, builder.Vehicles, request.Nights, persons, choice, BookingPaymentService.PerSeatAdvanceAmount);
            quote = new CustomQuote(persons, built.PerPersonPrice, built.TotalAmount, built.PackageTotal, persons, persons, built.PayNow, built.Balance);
        }
        else
        {
            var duration = await db.TripCustomDurations.AsNoTracking()
                .Include(d => d.PriceBands)
                .FirstOrDefaultAsync(d => d.TripId == trip.TripId && d.Nights == request.Nights, cancellationToken);
            if (duration is null || duration.PriceBands.Count == 0)
            {
                throw new ValidationAppException([$"{CustomDatePricing.DurationLabel(request.Nights)} isn't offered for this trip."]);
            }

            quote = CustomDatePricing.Quote(
                duration.PriceBands.Select(b => new PriceBand(b.MinPersons, b.MaxPersons, b.TotalPrice)).ToList(),
                persons, BookingPaymentService.PerSeatAdvanceAmount);
        }

        var customer = await db.Customers.FirstOrDefaultAsync(c => c.CustomerId == customerId, cancellationToken)
            ?? throw new NotFoundException("Customer not found.");

        PickupPoint? pickupPoint = null;
        // A group starting at the destination isn't picked up in Bhubaneswar.
        if (request.PickupPointId.HasValue && choice?.Departure != CustomTripDeparture.Destination)
        {
            pickupPoint = await db.PickupPoints.FirstOrDefaultAsync(
                p => p.PickupPointId == request.PickupPointId.Value && p.TripId == trip.TripId && !p.IsArchived, cancellationToken)
                ?? throw new NotFoundException("Pickup point not found for this trip.");
        }

        // One open custom checkout per customer per trip: a new one replaces the last unpaid one.
        var priorCustomRequests = await db.Bookings
            .Where(b => b.CustomerId == customerId && b.TripId == trip.TripId && b.IsCustom
                     && (b.BookingStatus == BookingStatus.AwaitingPayment || b.BookingStatus == BookingStatus.Pending))
            .ToListAsync(cancellationToken);

        var now = DateTime.UtcNow;
        // Overnight travel: the start is the night they leave; the road nights there and back aren't counted.
        // A customized trip starting at the destination has no road nights.
        var overnight = choice is null
            ? trip.CustomDatesOvernightTravel
            : CustomTripBuilderPricing.UsesOvernightTravel(trip.CustomDatesOvernightTravel, choice.Departure);
        var endDate = CustomDatePricing.EndDate(request.StartDate, request.Nights, overnight);
        var booking = new Booking
        {
            BookingNumber = await BookingNumbers.NextAsync(db, cancellationToken),
            CustomerId = customerId,
            TripId = trip.TripId,
            TripDateSlotId = null,
            IsCustom = true,
            CustomStartDate = request.StartDate,
            CustomEndDate = endDate,
            CustomNights = request.Nights,
            CustomPackageTotal = quote.PackageTotal,
            CustomBandMinPersons = built is null ? quote.BandMinPersons : null,
            CustomBandMaxPersons = built is null ? quote.BandMaxPersons : null,
            CustomDeparture = choice?.Departure,
            CustomDeparturePlace = choice is null ? null : CustomTripBuilderPricing.DepartureLabel(choice.Departure, builder!.Settings.DestinationName),
            CustomTransport = choice?.Departure == CustomTripDeparture.Bhubaneswar ? choice.Transport : null,
            CustomTrainIncluded = built?.TrainIncluded,
            CustomStayIncluded = choice?.IncludeStay,
            CustomFoodIncluded = choice?.IncludeFood,
            CustomVehicleName = built?.Vehicle?.Name,
            CustomPriceBreakdown = built is null ? null : CustomTripBuilderService.SerializeBreakdown(built.Breakdown),
            PickupPointId = pickupPoint?.PickupPointId,
            NumberOfSeats = persons,
            MaleCount = request.MaleCount,
            FemaleCount = request.FemaleCount,
            AmountPerPerson = quote.PerPersonPrice,
            TotalAmount = quote.TotalAmount,
            AdvanceAmount = 0,
            RemainingAmount = quote.TotalAmount,
            BookingStatus = BookingStatus.AwaitingPayment,
            PaymentStatus = PaymentStatus.Unpaid,
            BookingSource = BookingSource.Website,
            CustomerNotes = request.CustomerNotes,
            ClientRequestId = request.ClientRequestId,
            RequestedAt = now,
            CreatedAt = now,
            UpdatedAt = now
        };

        foreach (var prior in priorCustomRequests)
        {
            prior.BookingStatus = BookingStatus.Cancelled;
            prior.CancelledAt = now;
            prior.UpdatedAt = now;
            prior.AdminNotes = AppendNote(prior.AdminNotes, "Cancelled automatically — replaced by a newer custom-dates request.");
            BookingTimeline.Add(db, prior, BookingEventType.Cancelled, "Request replaced",
                "Replaced by a newer custom-dates request.", BookingTimeline.System, at: now);
        }

        db.Bookings.Add(booking);
        if (built is null)
        {
            BookingTimeline.Add(db, booking, BookingEventType.Requested, "Custom dates requested",
                $"{SeatsText(persons, request.MaleCount, request.FemaleCount)} · {CustomDatePricing.DurationLabel(request.Nights)}{(overnight ? " + overnight travel" : "")} · " +
                $"{request.StartDate:d MMM yyyy} → {endDate:d MMM yyyy} · {BookingTimeline.Money(quote.PackageTotal)} package " +
                $"({quote.BandMinPersons}–{quote.BandMaxPersons} persons) = {BookingTimeline.Money(quote.PerPersonPrice)} each · Total {BookingTimeline.Money(quote.TotalAmount)}",
                BookingTimeline.Customer, at: now);
        }
        else
        {
            // The customer sees their choices and total; the breakdown goes on an admin-only entry.
            BookingTimeline.Add(db, booking, BookingEventType.Requested, "Customized trip requested",
                $"{SeatsText(persons, request.MaleCount, request.FemaleCount)} · {CustomDatePricing.DurationLabel(request.Nights)}{(overnight ? " + overnight travel" : "")} · " +
                $"{request.StartDate:d MMM yyyy} → {endDate:d MMM yyyy} · {PackageSummary(booking)} · Total {BookingTimeline.Money(quote.TotalAmount)}",
                BookingTimeline.Customer, at: now);
            var b = built.Breakdown;
            BookingTimeline.Add(db, booking, BookingEventType.Requested, "Price breakdown (internal)",
                $"Vehicle {BookingTimeline.Money(b.Vehicle)} · Train {BookingTimeline.Money(b.Train)} · Stay {BookingTimeline.Money(b.Stay)} ({persons} × {b.Nights} night(s)) · " +
                $"Food {BookingTimeline.Money(b.Food)} ({persons} × {b.Days} day(s)) · Agency {BookingTimeline.Money(b.Agency)} · Rounding {BookingTimeline.Money(b.Rounding)}",
                BookingTimeline.System, visibleToCustomer: false, at: now);
        }

        db.TermsAcceptances.Add(new TermsAcceptance
        {
            CustomerId = customerId,
            Booking = booking,
            Version = TermsAndConditionsContent.Version,
            Text = TermsAndConditionsContent.Text,
            AcceptedAt = now
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException) when (request.ClientRequestId.HasValue)
        {
            var existingResult = await TryLoadExistingBookingResultAsync(customerId, request.ClientRequestId.Value, cancellationToken);
            if (existingResult is not null)
            {
                return existingResult;
            }

            throw;
        }

        var message = BuildWhatsAppMessage(booking, trip, customer);
        return new CreateBookingResult(MapToResponse(booking, trip, null, pickupPoint, isOwner: true, [], []), message);
    }

    private async Task<CreateBookingResult?> TryLoadExistingBookingResultAsync(int customerId, Guid clientRequestId, CancellationToken cancellationToken)
    {
        var existing = await db.Bookings
            .Include(b => b.Trip).ThenInclude(t => t.TripPhotos)
            .Include(b => b.TripDateSlot)
            .Include(b => b.Customer)
            .Include(b => b.PickupPoint)
            .Include(b => b.Refund)
            .FirstOrDefaultAsync(b => b.CustomerId == customerId && b.ClientRequestId == clientRequestId, cancellationToken);

        if (existing is null)
        {
            return null;
        }

        var message = BuildWhatsAppMessage(existing, existing.Trip, existing.Customer);
        return new CreateBookingResult(MapToResponse(existing, existing.Trip, existing.TripDateSlot, existing.PickupPoint, isOwner: true, [], []), message);
    }

    /// <summary>Bookings this customer made, plus ones the organizer added them to as a traveller (view-only).</summary>
    private IQueryable<Booking> VisibleToCustomer(int customerId) =>
        db.Bookings.Where(b => b.CustomerId == customerId || b.Travellers.Any(t => t.LinkedCustomerId == customerId));

    public async Task<PagedResult<BookingResponseDto>> GetCustomerBookingsAsync(int customerId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = VisibleToCustomer(customerId).Where(VisibleInMyBookings).OrderByDescending(b => b.RequestedAt);

        var totalCount = await query.CountAsync(cancellationToken);

        var bookings = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Include(b => b.Trip).ThenInclude(t => t.TripPhotos)
            .Include(b => b.TripDateSlot)
            .Include(b => b.PickupPoint)
            .Include(b => b.Refund)
            .ToListAsync(cancellationToken);

        var timelines = await GetCustomerTimelinesAsync(bookings.Select(b => b.BookingId).ToList(), cancellationToken);
        var payments = await GetCustomerPaymentsAsync(bookings.Where(b => b.CustomerId == customerId).Select(b => b.BookingId).ToList(), cancellationToken);
        var items = bookings.Select(b => MapToResponse(b, b.Trip, b.TripDateSlot, b.PickupPoint,
            isOwner: b.CustomerId == customerId, timelines.GetValueOrDefault(b.BookingId, []), payments.GetValueOrDefault(b.BookingId, []))).ToList();
        return new PagedResult<BookingResponseDto> { Items = items, TotalCount = totalCount, Page = page, PageSize = pageSize };
    }

    public async Task<BookingResponseDto> GetCustomerBookingDetailAsync(int customerId, int bookingId, CancellationToken cancellationToken = default)
    {
        var booking = await VisibleToCustomer(customerId)
            .Include(b => b.Trip).ThenInclude(t => t.TripPhotos)
            .Include(b => b.TripDateSlot)
            .Include(b => b.PickupPoint)
            .Include(b => b.Refund)
            .FirstOrDefaultAsync(b => b.BookingId == bookingId, cancellationToken)
            ?? throw new NotFoundException("Booking not found.");

        var timelines = await GetCustomerTimelinesAsync([bookingId], cancellationToken);
        var payments = booking.CustomerId == customerId ? await GetCustomerPaymentsAsync([bookingId], cancellationToken) : new();
        return MapToResponse(booking, booking.Trip, booking.TripDateSlot, booking.PickupPoint,
            isOwner: booking.CustomerId == customerId, timelines.GetValueOrDefault(bookingId, []), payments.GetValueOrDefault(bookingId, []));
    }

    private async Task<Dictionary<int, IReadOnlyList<BookingEventDto>>> GetCustomerTimelinesAsync(IReadOnlyList<int> bookingIds, CancellationToken cancellationToken)
    {
        var events = await db.BookingEvents.AsNoTracking()
            .Where(e => bookingIds.Contains(e.BookingId) && e.IsVisibleToCustomer)
            .OrderBy(e => e.CreatedAt).ThenBy(e => e.BookingEventId)
            .ToListAsync(cancellationToken);

        return events.GroupBy(e => e.BookingId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<BookingEventDto>)g.Select(MapEvent).ToList());
    }

    private async Task<Dictionary<int, IReadOnlyList<BookingPaymentDto>>> GetCustomerPaymentsAsync(IReadOnlyList<int> bookingIds, CancellationToken cancellationToken)
    {
        if (bookingIds.Count == 0)
        {
            return new();
        }

        var payments = await db.BookingPayments.AsNoTracking()
            .Where(p => bookingIds.Contains(p.BookingId))
            .OrderBy(p => p.PaidAt).ThenBy(p => p.BookingPaymentId)
            .ToListAsync(cancellationToken);

        return payments.GroupBy(p => p.BookingId).ToDictionary(g => g.Key, g => (IReadOnlyList<BookingPaymentDto>)g
            .Select(p => new BookingPaymentDto(p.BookingPaymentId, p.Amount, p.Method, p.Reference, p.Notes, p.RecordedBy, p.PaidAt))
            .ToList());
    }

    private static BookingEventDto MapEvent(BookingEvent e) => new(e.EventType, e.Title, e.Description, e.Actor, e.CreatedAt);

    // ---------- Admin: reads ----------

    public async Task<PagedResult<AdminBookingListItemDto>> GetAdminBookingsAsync(AdminBookingFilter filter, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = db.Bookings
            .Include(b => b.Customer)
            .Include(b => b.Trip)
            .Include(b => b.TripDateSlot)
            .Where(VisibleToAdmin);

        if (filter.BookingStatus.HasValue)
        {
            query = query.Where(b => b.BookingStatus == filter.BookingStatus.Value);
        }

        if (filter.PaymentStatus.HasValue)
        {
            query = query.Where(b => b.PaymentStatus == filter.PaymentStatus.Value);
        }

        if (filter.TripId.HasValue)
        {
            query = query.Where(b => b.TripId == filter.TripId.Value);
        }

        if (filter.FromDate.HasValue)
        {
            query = query.Where(b => b.TripDateSlot!.StartDate >= filter.FromDate.Value || b.CustomStartDate >= filter.FromDate.Value);
        }

        if (filter.ToDate.HasValue)
        {
            query = query.Where(b => b.TripDateSlot!.StartDate <= filter.ToDate.Value || b.CustomStartDate <= filter.ToDate.Value);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            // "GO-985676" or "985676" finds the booking by its number.
            var number = int.TryParse(filter.Search.Trim().Replace("GO-", "", StringComparison.OrdinalIgnoreCase), out var n) ? n : (int?)null;
            query = query.Where(b =>
                b.BookingNumber == number ||
                b.Customer.Name.Contains(filter.Search) ||
                (b.Customer.PhoneNumber != null && b.Customer.PhoneNumber.Contains(filter.Search)) ||
                b.Trip.Title.Contains(filter.Search));
        }

        query = query.OrderByDescending(b => b.RequestedAt);

        var totalCount = await query.CountAsync(cancellationToken);

        var bookings = await query
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = bookings.Select(MapToAdminListItem).ToList();
        return new PagedResult<AdminBookingListItemDto> { Items = items, TotalCount = totalCount, Page = page, PageSize = pageSize };
    }

    public async Task<AdminBookingDetailDto> GetAdminBookingDetailAsync(int bookingId, CancellationToken cancellationToken = default)
    {
        var booking = await db.Bookings
            .Include(b => b.Customer)
            .Include(b => b.Trip)
            .Include(b => b.TripDateSlot)
            .Include(b => b.PickupPoint)
            .FirstOrDefaultAsync(b => b.BookingId == bookingId, cancellationToken)
            ?? throw new NotFoundException("Booking not found.");

        var customerBookingCount = await db.Bookings.CountAsync(b => b.CustomerId == booking.CustomerId, cancellationToken);
        var payments = await GetPaymentDtosAsync(bookingId, cancellationToken);
        var couponCode = await db.CouponRedemptions
            .Where(r => r.BookingId == bookingId)
            .Select(r => r.CouponCode.Code)
            .FirstOrDefaultAsync(cancellationToken);
        var travellers = await db.BookingTravellers.AsNoTracking()
            .Where(t => t.BookingId == bookingId)
            .OrderBy(t => t.SeatNumber)
            .Select(t => new AdminTravellerDto(t.BookingTravellerId, t.SeatNumber, t.FullName, t.Gender, t.Age, t.AadhaarLast4,
                t.PhoneNumber, t.LinkedCustomerId, t.LinkedCustomer != null ? t.LinkedCustomer.Name : null))
            .ToListAsync(cancellationToken);
        var timeline = await db.BookingEvents.AsNoTracking()
            .Where(e => e.BookingId == bookingId)
            .OrderBy(e => e.CreatedAt).ThenBy(e => e.BookingEventId)
            .ToListAsync(cancellationToken);

        return new AdminBookingDetailDto(
            booking.BookingId,
            booking.Reference,
            booking.CustomerId,
            booking.Customer.Name,
            booking.Customer.PhoneNumber,
            booking.Customer.Email,
            customerBookingCount,
            booking.TripId,
            booking.Trip.Title,
            booking.TripDateSlotId,
            booking.StartDate,
            booking.EndDate,
            booking.TripDateSlot?.AvailableSeats ?? 0,
            booking.NumberOfSeats,
            booking.AmountPerPerson,
            booking.TotalAmount,
            booking.AdvanceAmount,
            booking.RemainingAmount,
            booking.BookingStatus,
            booking.PaymentStatus,
            booking.BookingSource,
            booking.CustomerNotes,
            booking.AdminNotes,
            booking.RequestedAt,
            booking.ConfirmedAt,
            booking.CancelledAt,
            booking.DiscountAmount,
            couponCode,
            payments,
            RoomAllocation.For(booking),
            booking.MaleCount,
            booking.FemaleCount,
            booking.CancellationReason,
            booking.RefundWaived,
            travellers,
            timeline.Select(MapEvent).ToList(),
            await db.BookingRefunds.AsNoTracking().Where(r => r.BookingId == bookingId).Select(Refunds.RefundService.ToAdminDto).FirstOrDefaultAsync(cancellationToken),
            booking.PickupPoint?.Location,
            booking.PickupPoint?.Time,
            booking.PickupPointId,
            booking.IsCustom,
            CustomDetailsOf(booking),
            CustomTripBuilderService.ReadBreakdown(booking.CustomPriceBreakdown));
    }

    private async Task<IReadOnlyList<BookingPaymentDto>> GetPaymentDtosAsync(int bookingId, CancellationToken cancellationToken) =>
        await db.BookingPayments.AsNoTracking()
            .Where(p => p.BookingId == bookingId)
            .OrderBy(p => p.PaidAt).ThenBy(p => p.BookingPaymentId)
            .Select(p => new BookingPaymentDto(p.BookingPaymentId, p.Amount, p.Method, p.Reference, p.Notes, p.RecordedBy, p.PaidAt))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<AdminBookingListItemDto>> GetBookingsForTripAsync(int tripId, CancellationToken cancellationToken = default)
    {
        var bookings = await db.Bookings
            .Include(b => b.Customer)
            .Include(b => b.Trip)
            .Include(b => b.TripDateSlot)
            .Where(b => b.TripId == tripId)
            .Where(VisibleToAdmin)
            .OrderByDescending(b => b.RequestedAt)
            .ToListAsync(cancellationToken);

        return bookings.Select(MapToAdminListItem).ToList();
    }

    public async Task<IReadOnlyList<AdminBookingListItemDto>> GetBookingsForDateSlotAsync(int dateSlotId, CancellationToken cancellationToken = default)
    {
        var bookings = await db.Bookings
            .Include(b => b.Customer)
            .Include(b => b.Trip)
            .Include(b => b.TripDateSlot)
            .Where(b => b.TripDateSlotId == dateSlotId)
            .Where(VisibleToAdmin)
            .OrderByDescending(b => b.RequestedAt)
            .ToListAsync(cancellationToken);

        return bookings.Select(MapToAdminListItem).ToList();
    }

    // ---------- Admin: writes ----------

    /// <summary>
    /// Phone/WhatsApp/walk-in booking the organizer has already been paid for: the booking is created
    /// and confirmed (seats deducted, payment recorded) in one transaction, through the same confirm
    /// path an online payment uses. Nothing is created if the seats aren't there.
    /// </summary>
    public async Task<int> CreateManualBookingAsync(CreateManualBookingRequest request, CancellationToken cancellationToken = default)
    {
        var trip = await db.Trips.FirstOrDefaultAsync(t => t.TripId == request.TripId, cancellationToken)
            ?? throw new NotFoundException("Trip not found.");

        TripDateSlot? slot = null;
        CustomQuote? customQuote = null;
        DateOnly? customStart = null;
        DateOnly? customEnd = null;
        decimal pricePerPerson;
        if (request.CustomNights is { } customNights)
        {
            // Custom dates booked by the organizer (phone / walk-in): no lead-time rule, just not in the
            // past. Priced from the trip's stored group-size bands, exactly like a website custom booking.
            customStart = request.CustomStartDate ?? throw new ValidationAppException(["Choose the custom start date."]);
            if (TripCalendar.HasDeparted(customStart.Value))
            {
                throw new ValidationAppException(["The custom start date has already passed."]);
            }

            var duration = await db.TripCustomDurations.AsNoTracking()
                .Include(d => d.PriceBands)
                .FirstOrDefaultAsync(d => d.TripId == trip.TripId && d.Nights == customNights, cancellationToken);
            if (duration is null || duration.PriceBands.Count == 0)
            {
                throw new ValidationAppException([$"{CustomDatePricing.DurationLabel(customNights)} isn't offered for this trip — set its price in Edit trip → Choose your own dates."]);
            }

            customQuote = CustomDatePricing.Quote(
                duration.PriceBands.Select(b => new PriceBand(b.MinPersons, b.MaxPersons, b.TotalPrice)).ToList(),
                request.NumberOfSeats, BookingPaymentService.PerSeatAdvanceAmount);
            customEnd = CustomDatePricing.EndDate(customStart.Value, customNights, trip.CustomDatesOvernightTravel);
            pricePerPerson = customQuote.PerPersonPrice;
        }
        else
        {
            slot = await db.TripDateSlots.FirstOrDefaultAsync(s => s.TripDateSlotId == request.TripDateSlotId && s.TripId == request.TripId, cancellationToken)
                ?? throw new NotFoundException("Date slot not found.");

            SlotBookingRules.EnsureBookableByAdmin(slot, request.NumberOfSeats);

            // The discount comes off the total recomputed here from the stored trip price, and must leave
            // something to pay (a manual booking is only created once paid).
            pricePerPerson = SlotPricing.PricePerPerson(trip, slot, TripCalendar.Today());
        }
        var tripTotal = pricePerPerson * request.NumberOfSeats;
        var discount = decimal.Round(request.DiscountAmount, 2);
        if (discount < 0 || discount >= tripTotal)
        {
            throw new ValidationAppException([$"Discount must be at least 0 and less than the trip total of Rs {tripTotal:N2}."]);
        }

        var totalAmount = tripTotal - discount;
        if (request.AmountPaid <= 0 || request.AmountPaid > totalAmount)
        {
            throw new ValidationAppException([$"Amount paid must be more than 0 and at most the total of Rs {totalAmount:N2}."]);
        }

        if (!request.CustomerId.HasValue)
        {
            var phoneTaken = await db.Customers.AnyAsync(c => c.PhoneNumber == request.NewCustomerPhoneNumber, cancellationToken);
            if (phoneTaken)
            {
                throw new ConflictException("A customer with this phone number already exists. Use the existing-customer picker instead.");
            }
        }

        ConfirmedBooking confirmed;
        await using (var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken))
        {
            try
            {
                int customerId;
                var now = DateTime.UtcNow;
                if (request.CustomerId.HasValue)
                {
                    var exists = await db.Customers.AnyAsync(c => c.CustomerId == request.CustomerId.Value, cancellationToken);
                    if (!exists)
                    {
                        throw new NotFoundException("Customer not found.");
                    }

                    customerId = request.CustomerId.Value;
                }
                else
                {
                    var newCustomer = new Customer
                    {
                        Name = request.NewCustomerName!,
                        PhoneNumber = request.NewCustomerPhoneNumber!,
                        Email = request.NewCustomerEmail,
                        LeadSource = request.BookingSource switch
                        {
                            BookingSource.Phone => LeadSource.Phone,
                            BookingSource.WhatsApp => LeadSource.WhatsApp,
                            BookingSource.Offline => LeadSource.WalkIn,
                            _ => LeadSource.Website
                        },
                        IsVerified = false,
                        FailedLoginAttempts = 0,
                        CreatedAt = now,
                        UpdatedAt = now
                    };

                    db.Customers.Add(newCustomer);
                    await db.SaveChangesAsync(cancellationToken);
                    customerId = newCustomer.CustomerId;
                }

                // Inserted unpaid only for the instant before the confirm below, inside this
                // transaction, so it is never visible (or left behind) unpaid.
                var booking = new Booking
                {
                    BookingNumber = await BookingNumbers.NextAsync(db, cancellationToken),
                    CustomerId = customerId,
                    TripId = trip.TripId,
                    TripDateSlotId = slot?.TripDateSlotId,
                    IsCustom = customQuote is not null,
                    CustomStartDate = customStart,
                    CustomEndDate = customEnd,
                    CustomNights = request.CustomNights,
                    CustomPackageTotal = customQuote?.PackageTotal,
                    CustomBandMinPersons = customQuote?.BandMinPersons,
                    CustomBandMaxPersons = customQuote?.BandMaxPersons,
                    MaleCount = request.MaleCount,
                    FemaleCount = request.FemaleCount,
                    RoomsOverride = request.Rooms,
                    NumberOfSeats = request.NumberOfSeats,
                    AmountPerPerson = pricePerPerson,
                    TotalAmount = totalAmount,
                    AdvanceAmount = 0,
                    RemainingAmount = totalAmount,
                    BookingStatus = BookingStatus.AwaitingPayment,
                    PaymentStatus = PaymentStatus.Unpaid,
                    BookingSource = request.BookingSource,
                    AdminNotes = request.AdminNotes,
                    RequestedAt = now,
                    CreatedAt = now,
                    UpdatedAt = now
                };

                db.Bookings.Add(booking);
                BookingTimeline.Add(db, booking, BookingEventType.Created, "Booking created by Ghumo Odisha",
                    (customQuote is not null
                        ? $"{request.NumberOfSeats} person(s) · custom dates {CustomDatePricing.DurationLabel(request.CustomNights!.Value)} · {customStart:d MMM yyyy} → {customEnd:d MMM yyyy} · " +
                          $"{BookingTimeline.Money(customQuote.PackageTotal)} package = {BookingTimeline.Money(customQuote.PerPersonPrice)} each · booked via {request.BookingSource}"
                        : $"{request.NumberOfSeats} seat(s) for {slot!.StartDate:d MMM yyyy} · booked via {request.BookingSource}") +
                    (discount > 0 ? $" · {BookingTimeline.Money(discount)} discount" : ""),
                    BookingTimeline.Admin, at: now);
                await db.SaveChangesAsync(cancellationToken);
                // Drop the tracked copy so the confirm's locked re-read loads the row fresh.
                db.ChangeTracker.Clear();

                confirmed = await ConfirmInTransactionAsync(booking.BookingId,
                    new ConfirmBookingRequest(request.AmountPaid, discount, null, request.PaymentMethod, request.PaymentReference), cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        }

        await NotifyConfirmedAsync(confirmed, cancellationToken);
        return confirmed.Booking.BookingId;
    }

    public async Task ConfirmBookingAsync(int bookingId, ConfirmBookingRequest request, CancellationToken cancellationToken = default)
    {
        ConfirmedBooking confirmed;
        await using (var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken))
        {
            try
            {
                confirmed = await ConfirmInTransactionAsync(bookingId, request, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch
            {
                await transaction.RollbackAsync(cancellationToken);
                throw;
            }
        }

        await NotifyConfirmedAsync(confirmed, cancellationToken);
    }

    private sealed record ConfirmedBooking(Booking Booking, Trip Trip, TripDateSlot Slot);

    /// <summary>
    /// A custom-dates booking has no departure row; this unsaved copy carries its own dates into the
    /// confirmation email / WhatsApp, which are written around a departure. Never attached or saved.
    /// </summary>
    private static TripDateSlot CustomDatesStandIn(Booking booking) => new()
    {
        TripId = booking.TripId,
        StartDate = booking.CustomStartDate!.Value,
        EndDate = booking.CustomEndDate!.Value,
        Status = TripDateSlotStatus.Active,
    };

    /// <summary>
    /// The one confirm (and so the one seat deduction) path. Must run inside the caller's open
    /// transaction; saves but doesn't commit.
    /// </summary>
    private async Task<ConfirmedBooking> ConfirmInTransactionAsync(int bookingId, ConfirmBookingRequest request, CancellationToken cancellationToken)
    {
        var booking = await db.Bookings
            .FromSqlInterpolated($"SELECT * FROM Bookings WHERE BookingId = {bookingId} FOR UPDATE")
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("Booking not found.");

        if (booking.BookingStatus is not (BookingStatus.AwaitingPayment or BookingStatus.Pending))
        {
            throw new ConflictException("This booking is already confirmed or closed.");
        }

        var trip = await db.Trips.AsNoTracking().FirstOrDefaultAsync(t => t.TripId == booking.TripId, cancellationToken)
            ?? throw new NotFoundException("Trip not found.");

        TripDateSlot slot;
        decimal pricePerPerson;
        if (booking.IsCustom)
        {
            // Own dates: no departure to lock and no seats to take. The price is the one the server
            // worked out from the trip's stored group-size bands when the request was made.
            if (TripCalendar.HasDeparted(booking.CustomStartDate!.Value))
            {
                throw new DepartureClosedException("These travel dates have already passed.");
            }

            slot = CustomDatesStandIn(booking);
            pricePerPerson = booking.AmountPerPerson;
        }
        else
        {
            slot = await db.TripDateSlots
                .FromSqlInterpolated($"SELECT * FROM TripDateSlots WHERE TripDateSlotId = {booking.TripDateSlotId} FOR UPDATE")
                .AsNoTracking()
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new NotFoundException("Date slot not found.");

            if (slot.Status != TripDateSlotStatus.Active || TripCalendar.HasDeparted(slot.StartDate))
            {
                throw new DepartureClosedException();
            }

            // Recomputed from stored prices: the departure/early-booking price in force when the booking was made.
            pricePerPerson = SlotPricing.PricePerPerson(trip, slot, booking);
        }

        if (request.DiscountAmount < 0)
        {
            throw new ValidationAppException(["Discount amount cannot be negative."]);
        }

        var totalAmount = pricePerPerson * booking.NumberOfSeats - request.DiscountAmount;
        if (totalAmount < 0)
        {
            throw new ValidationAppException(["Discount amount cannot exceed the trip total."]);
        }

        if (request.AdvanceAmount < 0 || request.AdvanceAmount > totalAmount)
        {
            throw new ValidationAppException([$"Advance amount must be between 0 and {totalAmount}."]);
        }

        if (!booking.IsCustom)
        {
            await DeductSeatsAsync(slot, booking.NumberOfSeats, cancellationToken);
        }

        var now = DateTime.UtcNow;
        booking.AmountPerPerson = pricePerPerson;
        booking.TotalAmount = totalAmount;
        booking.DiscountAmount = request.DiscountAmount;
        booking.AdvanceAmount = request.AdvanceAmount;
        if (request.AdvanceAmount > 0)
        {
            var isOnline = !string.IsNullOrWhiteSpace(request.RazorpayPaymentId) || request.Method == PaymentMethod.Razorpay;
            db.BookingPayments.Add(new BookingPayment
            {
                BookingId = booking.BookingId,
                Amount = request.AdvanceAmount,
                Method = isOnline ? PaymentMethod.Razorpay : request.Method ?? PaymentMethod.Cash,
                Reference = request.RazorpayPaymentId ?? request.PaymentReference,
                Notes = isOnline ? "Booking advance paid online" : "Advance collected at confirmation",
                RecordedBy = isOnline ? PaymentRecordedBy.Customer : PaymentRecordedBy.Admin,
                PaidAt = now,
                CreatedAt = now
            });
        }
        booking.RemainingAmount = totalAmount - request.AdvanceAmount;
        booking.BookingStatus = BookingStatus.Confirmed;
        booking.PaymentStatus = ComputePaymentStatus(request.AdvanceAmount, totalAmount);
        booking.ConfirmedAt = now;
        booking.UpdatedAt = now;

        if (!string.IsNullOrWhiteSpace(request.RazorpayPaymentId))
        {
            booking.RazorpayPaymentId = request.RazorpayPaymentId;
        }

        var paidOnline = !string.IsNullOrWhiteSpace(request.RazorpayPaymentId) || request.Method == PaymentMethod.Razorpay;
        var advanceNote = request.AdvanceAmount > 0
            ? $" · {BookingTimeline.Money(request.AdvanceAmount)} paid {BookingTimeline.MethodLabel(paidOnline ? PaymentMethod.Razorpay : request.Method ?? PaymentMethod.Cash)}"
            : "";
        BookingTimeline.Add(db, booking, BookingEventType.Confirmed, "Booking confirmed",
            $"{booking.NumberOfSeats} seat(s) reserved{advanceNote} · Balance {BookingTimeline.Money(booking.RemainingAmount)}",
            paidOnline ? BookingTimeline.Customer : BookingTimeline.Admin, at: now);

        await db.SaveChangesAsync(cancellationToken);
        return new ConfirmedBooking(booking, trip, slot);
    }

    // Outside the transaction on purpose: a WhatsApp failure must never roll back a
    // successful, already-committed seat confirmation.
    private async Task NotifyConfirmedAsync(ConfirmedBooking confirmed, CancellationToken cancellationToken)
    {
        await SyncCrmAsync(confirmed.Booking.BookingId, cancellationToken);
        var customer = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.CustomerId == confirmed.Booking.CustomerId, cancellationToken);
        if (customer is not null)
        {
            await NotifyBookingConfirmedAsync(confirmed.Booking, confirmed.Trip, confirmed.Slot, customer, cancellationToken);
        }
    }

    public async Task AddPaymentAsync(int bookingId, AddBookingPaymentRequest request, CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            // Locked so two admins recording the same cash at once can't both pass the balance check.
            var booking = await db.Bookings
                .FromSqlInterpolated($"SELECT * FROM Bookings WHERE BookingId = {bookingId} FOR UPDATE")
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new NotFoundException("Booking not found.");

            if (booking.BookingStatus is not (BookingStatus.Confirmed or BookingStatus.Completed))
            {
                throw new ConflictException("Payments can only be added to a confirmed booking.");
            }

            var amount = decimal.Round(request.Amount, 2);
            if (amount <= 0)
            {
                throw new ValidationAppException(["Amount must be greater than zero."]);
            }

            if (amount > booking.RemainingAmount)
            {
                throw new ValidationAppException([$"Amount can't be more than the balance due of Rs {booking.RemainingAmount:N2}."]);
            }

            var now = DateTime.UtcNow;
            db.BookingPayments.Add(new BookingPayment
            {
                BookingId = booking.BookingId,
                Amount = amount,
                Method = request.Method,
                Reference = string.IsNullOrWhiteSpace(request.Reference) ? null : request.Reference.Trim(),
                Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
                RecordedBy = PaymentRecordedBy.Admin,
                PaidAt = request.PaidAt?.ToUniversalTime() ?? now,
                CreatedAt = now
            });

            ApplyAmountPaid(booking, booking.AdvanceAmount + amount, now);
            BookingTimeline.Add(db, booking, BookingEventType.PaymentReceived, "Payment received",
                $"{BookingTimeline.Money(amount)} via {BookingTimeline.MethodLabel(request.Method)} · " +
                (booking.RemainingAmount > 0 ? $"Balance {BookingTimeline.Money(booking.RemainingAmount)}" : "Fully paid"),
                BookingTimeline.Admin, at: now);

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }

        // Receipt with the updated invoice — after the commit, and never able to undo the payment.
        if (bookingEmails is not null)
        {
            await bookingEmails.SendPaymentReceivedAsync(bookingId, decimal.Round(request.Amount, 2), BookingTimeline.MethodLabel(request.Method), cancellationToken);
        }
    }

    public async Task RemovePaymentAsync(int bookingId, int bookingPaymentId, CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            var booking = await db.Bookings
                .FromSqlInterpolated($"SELECT * FROM Bookings WHERE BookingId = {bookingId} FOR UPDATE")
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new NotFoundException("Booking not found.");

            if (booking.BookingStatus is not (BookingStatus.Confirmed or BookingStatus.Completed))
            {
                throw new ConflictException("Payments can only be changed on a confirmed booking.");
            }

            var payment = await db.BookingPayments
                .FirstOrDefaultAsync(p => p.BookingPaymentId == bookingPaymentId && p.BookingId == bookingId, cancellationToken)
                ?? throw new NotFoundException("Payment not found.");

            // Money taken online can only go back to the customer through a Razorpay refund (cancel),
            // never by deleting the record of it.
            if (payment.Method == PaymentMethod.Razorpay)
            {
                throw new ConflictException("Online payments can't be removed — cancel the booking to refund them.");
            }

            db.BookingPayments.Remove(payment);
            ApplyAmountPaid(booking, booking.AdvanceAmount - payment.Amount, DateTime.UtcNow);
            BookingTimeline.Add(db, booking, BookingEventType.PaymentRemoved, "Payment entry removed",
                $"{BookingTimeline.Money(payment.Amount)} {BookingTimeline.MethodLabel(payment.Method)} entry from {payment.PaidAt:d MMM yyyy} removed · Balance {BookingTimeline.Money(booking.RemainingAmount)}",
                BookingTimeline.Admin, visibleToCustomer: false);

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task ChangeSeatsAsync(int bookingId, ChangeSeatsRequest request, CancellationToken cancellationToken = default)
    {
        var reason = request.Reason?.Trim();
        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new ValidationAppException(["A reason is required to change the seats."]);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            var booking = await db.Bookings
                .FromSqlInterpolated($"SELECT * FROM Bookings WHERE BookingId = {bookingId} FOR UPDATE")
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new NotFoundException("Booking not found.");

            if (booking.BookingStatus is not (BookingStatus.AwaitingPayment or BookingStatus.Pending or BookingStatus.Confirmed))
            {
                throw new ConflictException("Seats can only be changed on a requested, pending or confirmed booking.");
            }

            // A custom package is priced for its group size (a different size can fall in another
            // band), so it isn't resized here — cancel it and book the new group size instead.
            if (booking.IsCustom)
            {
                throw new ConflictException("Travellers can't be changed on a custom-dates booking — its price depends on the group size. Cancel it and book again.");
            }

            var oldSeats = booking.NumberOfSeats;
            var newSeats = request.NumberOfSeats;
            if (newSeats < 1)
            {
                throw new ValidationAppException(["A booking needs at least 1 seat — cancel it instead."]);
            }

            if (newSeats == oldSeats)
            {
                throw new ValidationAppException([$"This booking already has {oldSeats} seat(s)."]);
            }

            var travellersOnDroppedSeats = await db.BookingTravellers
                .Where(t => t.BookingId == bookingId && t.SeatNumber > newSeats)
                .Select(t => t.SeatNumber)
                .OrderBy(n => n)
                .ToListAsync(cancellationToken);
            if (travellersOnDroppedSeats.Count > 0)
            {
                throw new ConflictException(
                    $"Seat(s) {string.Join(", ", travellersOnDroppedSeats)} still have traveller details. Remove those travellers first.");
            }

            var slot = await db.TripDateSlots
                .FromSqlInterpolated($"SELECT * FROM TripDateSlots WHERE TripDateSlotId = {booking.TripDateSlotId} FOR UPDATE")
                .AsNoTracking()
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new NotFoundException("Date slot not found.");

            var delta = newSeats - oldSeats;
            if (booking.BookingStatus == BookingStatus.Confirmed)
            {
                // A confirmed booking already holds its seats: take or give back only the difference,
                // through the same guarded paths Confirm and Cancel use.
                if (delta > 0)
                {
                    if (slot.Status != TripDateSlotStatus.Active || TripCalendar.HasDeparted(slot.StartDate))
                    {
                        throw new DepartureClosedException();
                    }

                    await DeductSeatsAsync(slot, delta, cancellationToken);
                }
                else
                {
                    await db.Database.ExecuteSqlInterpolatedAsync(
                        $"UPDATE TripDateSlots SET AvailableSeats = LEAST(AvailableSeats + {-delta}, TotalSeats), UpdatedAt = UTC_TIMESTAMP(6) WHERE TripDateSlotId = {slot.TripDateSlotId}",
                        cancellationToken);
                }
            }
            else if (delta > 0)
            {
                // Not confirmed yet, so nothing is deducted — but don't let it grow past what could ever be confirmed.
                SlotBookingRules.EnsureBookableByAdmin(slot, newSeats);
            }

            var now = DateTime.UtcNow;
            booking.NumberOfSeats = newSeats;
            // Rooms the organizer set stay, but never more than the travellers left.
            if (booking.RoomsOverride > newSeats) booking.RoomsOverride = newSeats;
            booking.TotalAmount = Math.Max(0, booking.AmountPerPerson * newSeats - booking.DiscountAmount);
            booking.RemainingAmount = Math.Max(0, booking.TotalAmount - booking.AdvanceAmount);
            if (booking.BookingStatus == BookingStatus.Confirmed)
            {
                booking.PaymentStatus = ComputePaymentStatus(booking.AdvanceAmount, booking.TotalAmount);
            }
            else
            {
                // Any Razorpay order quoted for the old seat count is void — the next payment attempt re-quotes.
                booking.RazorpayOrderId = null;
                booking.PendingAdvanceAmount = null;
                booking.PendingDiscountAmount = null;
                booking.PendingCouponCodeId = null;
                booking.PendingCouponDiscountAmount = null;
            }
            booking.UpdatedAt = now;

            var genderNote = "";
            if ((booking.MaleCount ?? 0) + (booking.FemaleCount ?? 0) > newSeats)
            {
                booking.MaleCount = null;
                booking.FemaleCount = null;
                genderNote = " · Male/female count cleared — please re-enter";
            }

            // Commission follows the seats actually travelling, at the per-seat rate snapshotted at redemption.
            var redemption = await db.CouponRedemptions.FirstOrDefaultAsync(r => r.BookingId == bookingId, cancellationToken);
            if (redemption is not null && redemption.NumberOfSeats > 0)
            {
                var perSeat = redemption.CommissionAmount / redemption.NumberOfSeats;
                redemption.NumberOfSeats = newSeats;
                redemption.CommissionAmount = decimal.Round(perSeat * newSeats, 2);
            }

            var excess = booking.AdvanceAmount - booking.TotalAmount;
            var excessNote = excess > 0 ? $" · {BookingTimeline.Money(excess)} already paid above the new total is non-refundable" : "";
            BookingTimeline.Add(db, booking, BookingEventType.SeatsChanged, $"Seats changed from {oldSeats} to {newSeats}",
                $"New total {BookingTimeline.Money(booking.TotalAmount)} · {RoomAllocation.For(booking)} room(s) · Reason: {reason}{excessNote}{genderNote}",
                BookingTimeline.Admin, at: now);

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private static void ApplyAmountPaid(Booking booking, decimal amountPaid, DateTime now)
    {
        booking.AdvanceAmount = amountPaid;
        // Floors at zero: after a seat reduction the customer may have paid more than the new total (no refunds).
        booking.RemainingAmount = Math.Max(0, booking.TotalAmount - amountPaid);
        booking.PaymentStatus = ComputePaymentStatus(amountPaid, booking.TotalAmount);
        booking.UpdatedAt = now;
    }

    public async Task RejectBookingAsync(int bookingId, RejectBookingRequest request, CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            var booking = await db.Bookings
                .FromSqlInterpolated($"SELECT * FROM Bookings WHERE BookingId = {bookingId} FOR UPDATE")
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new NotFoundException("Booking not found.");

            if (booking.BookingStatus is not (BookingStatus.AwaitingPayment or BookingStatus.Pending))
            {
                throw new ConflictException("Only requested or pending bookings can be rejected.");
            }

            var now = DateTime.UtcNow;
            booking.BookingStatus = BookingStatus.Rejected;
            booking.UpdatedAt = now;
            if (!string.IsNullOrWhiteSpace(request.AdminNotes))
            {
                booking.AdminNotes = request.AdminNotes;
            }

            BookingTimeline.Add(db, booking, BookingEventType.Rejected, "Booking request declined",
                "This request couldn't be accepted. No payment was taken.", BookingTimeline.Admin, at: now);

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task CancelBookingAsync(int bookingId, CancelBookingRequest request, CancellationToken cancellationToken = default)
    {
        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();

        if (request.WaiveRefund)
        {
            // Admin's call to keep what was paid (e.g. a late cancellation) — no refund is queued.
            if (reason is null)
            {
                throw new ValidationAppException(["A reason is required to cancel without a refund."]);
            }

            await CancelInternalAsync(bookingId, AppendNote(request.AdminNotes, $"Cancelled without refund: {reason}"),
                BookingTimeline.Admin, reason, refundWaived: true, cancellationToken);
            return;
        }

        // Never refunds on the spot — anything paid becomes a Pending refund on the admin's Refunds screen.
        await CancelInternalAsync(bookingId, request.AdminNotes, BookingTimeline.Admin, reason, refundWaived: false, cancellationToken);
    }

    public async Task<BookingResponseDto> CancelOwnBookingAsync(int customerId, int bookingId, CancellationToken cancellationToken = default)
    {
        // A lightweight read first — no lock yet — just to give a clear rejection before we'd ever
        // touch Razorpay or the guarded seat-restore path.
        var preCheck = await db.Bookings
            .Include(b => b.TripDateSlot)
            .FirstOrDefaultAsync(b => b.BookingId == bookingId && b.CustomerId == customerId, cancellationToken)
            ?? throw new NotFoundException("Booking not found.");

        if (preCheck.BookingStatus is BookingStatus.AwaitingPayment or BookingStatus.Pending)
        {
            // Nothing was ever charged (AdvanceAmount is always 0 pre-confirm) and no seats were
            // ever deducted — withdrawing the request is just a status flip, no refund/restore needed.
            await WithdrawRequestedInternalAsync(bookingId, "Withdrawn by customer before confirmation.", cancellationToken);
            return await GetCustomerBookingDetailAsync(customerId, bookingId, cancellationToken);
        }

        if (preCheck.BookingStatus != BookingStatus.Confirmed)
        {
            throw new ConflictException("This booking can no longer be cancelled.");
        }

        var tripStartUtc = preCheck.StartDate.ToDateTime(TimeOnly.MinValue);
        if (DateTime.UtcNow > tripStartUtc.AddHours(-CancellationWindowHours))
        {
            throw new ConflictException($"Cancellations are only allowed up to {CancellationWindowHours} hours before the trip starts. Please contact us directly.");
        }

        // The refund is queued for the admin (Refunds screen), not paid out here.
        await CancelInternalAsync(bookingId, "Cancelled by customer.", BookingTimeline.Customer, reason: null, refundWaived: false, cancellationToken);
        return await GetCustomerBookingDetailAsync(customerId, bookingId, cancellationToken);
    }

    /// <summary>
    /// The only code that ever decreases AvailableSeats. Must run inside the caller's transaction,
    /// after the slot row has been locked with SELECT ... FOR UPDATE. The WHERE guard makes an
    /// oversell impossible even if the caller's own availability check raced another booking.
    /// </summary>
    private async Task DeductSeatsAsync(TripDateSlot lockedSlot, int seats, CancellationToken cancellationToken)
    {
        var affectedRows = await db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE TripDateSlots SET AvailableSeats = AvailableSeats - {seats}, UpdatedAt = UTC_TIMESTAMP(6) WHERE TripDateSlotId = {lockedSlot.TripDateSlotId} AND AvailableSeats >= {seats}",
            cancellationToken);

        if (affectedRows != 1)
        {
            throw new InsufficientSeatsException(lockedSlot.AvailableSeats);
        }
    }

    /// <summary>"2 Gents, 1 Lady" for the confirmation message; just the seat count when the split isn't known.</summary>
    internal static string PassengersText(Booking booking)
    {
        if (booking.MaleCount is null && booking.FemaleCount is null)
        {
            return booking.NumberOfSeats.ToString(CultureInfo.InvariantCulture);
        }
        var parts = new List<string>();
        if (booking.MaleCount is > 0) parts.Add(booking.MaleCount == 1 ? "1 Gent" : $"{booking.MaleCount} Gents");
        if (booking.FemaleCount is > 0) parts.Add(booking.FemaleCount == 1 ? "1 Lady" : $"{booking.FemaleCount} Ladies");
        return parts.Count > 0 ? string.Join(", ", parts) : booking.NumberOfSeats.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>"3 seat(s) (2 gents, 1 lady)" — or just the seats when the split isn't known.</summary>
    internal static string SeatsText(int seats, int? gents, int? ladies) =>
        gents is null && ladies is null
            ? $"{seats} seat(s)"
            : $"{seats} seat(s) ({gents ?? 0} {((gents ?? 0) == 1 ? "gent" : "gents")}, {ladies ?? 0} {((ladies ?? 0) == 1 ? "lady" : "ladies")})";

    private static string? AppendNote(string? existing, string note) =>
        string.IsNullOrWhiteSpace(existing) ? note : $"{existing} — {note}";

    /// <summary>
    /// The one cancel path (customer and admin): restores seats and, unless the refund is waived,
    /// queues whatever was paid as a Pending <see cref="BookingRefund"/> — all in one transaction,
    /// guarded by the Confirmed status check so a repeat cancel can't restore seats or queue twice.
    /// </summary>
    private async Task CancelInternalAsync(int bookingId, string? adminNotes, string actor, string? reason,
        bool refundWaived, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            var booking = await db.Bookings
                .FromSqlInterpolated($"SELECT * FROM Bookings WHERE BookingId = {bookingId} FOR UPDATE")
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new NotFoundException("Booking not found.");

            if (booking.BookingStatus != BookingStatus.Confirmed)
            {
                throw new ConflictException("Only confirmed bookings can be cancelled.");
            }

            // Custom-dates bookings never took seats from a departure, so there's nothing to give back.
            if (!booking.IsCustom)
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE TripDateSlots SET AvailableSeats = LEAST(AvailableSeats + {booking.NumberOfSeats}, TotalSeats), UpdatedAt = UTC_TIMESTAMP(6) WHERE TripDateSlotId = {booking.TripDateSlotId}",
                    cancellationToken);
            }

            var now = DateTime.UtcNow;
            var queueRefund = !refundWaived && booking.AdvanceAmount > 0;
            booking.BookingStatus = BookingStatus.Cancelled;
            // Waived: what was paid stays paid (and is shown that way). Otherwise the payment status
            // becomes RefundPending and only turns Refunded when the admin marks the refund settled.
            if (queueRefund)
            {
                booking.PaymentStatus = PaymentStatus.RefundPending;
                db.BookingRefunds.Add(new BookingRefund
                {
                    BookingId = booking.BookingId,
                    AmountPaid = booking.AdvanceAmount,
                    Amount = booking.AdvanceAmount,
                    Status = RefundStatus.Pending,
                    RequestedBy = actor,
                    RequestedAt = now,
                    CreatedAt = now,
                    UpdatedAt = now
                });
            }
            booking.RefundWaived = refundWaived;
            booking.CancellationReason = reason;
            booking.CancelledAt = now;
            booking.UpdatedAt = now;
            if (!string.IsNullOrWhiteSpace(adminNotes))
            {
                booking.AdminNotes = adminNotes;
            }

            string refundNote;
            if (refundWaived)
            {
                refundNote = booking.AdvanceAmount > 0 ? $"No refund — {BookingTimeline.Money(booking.AdvanceAmount)} paid is retained" : "No payment was made";
            }
            else
            {
                refundNote = queueRefund ? $"Refund of {BookingTimeline.Money(booking.AdvanceAmount)} requested" : "No payment was made";
            }

            BookingTimeline.Add(db, booking, BookingEventType.Cancelled, "Booking cancelled",
                reason is null ? refundNote : $"{refundNote} · Reason: {reason}", actor, at: now);

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }

        await SyncCrmAsync(bookingId, cancellationToken);

        // After the commit, best-effort: an email problem never undoes the cancellation.
        if (bookingEmails is not null)
        {
            await bookingEmails.SendBookingCancelledAsync(bookingId, cancellationToken);
        }
    }

    private async Task WithdrawRequestedInternalAsync(int bookingId, string adminNotes, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            // FOR UPDATE here isn't guarding a seat count — it's what makes this safe against an
            // admin confirming the same booking in the same instant: whichever transaction gets
            // the row lock first decides the outcome, and the status re-check below rejects the loser.
            var booking = await db.Bookings
                .FromSqlInterpolated($"SELECT * FROM Bookings WHERE BookingId = {bookingId} FOR UPDATE")
                .SingleOrDefaultAsync(cancellationToken)
                ?? throw new NotFoundException("Booking not found.");

            if (booking.BookingStatus is not (BookingStatus.AwaitingPayment or BookingStatus.Pending))
            {
                throw new ConflictException("This booking can no longer be cancelled.");
            }

            var now = DateTime.UtcNow;
            booking.BookingStatus = BookingStatus.Cancelled;
            booking.CancelledAt = now;
            booking.UpdatedAt = now;
            booking.AdminNotes = adminNotes;
            BookingTimeline.Add(db, booking, BookingEventType.Cancelled, "Request withdrawn",
                "Withdrawn before confirmation — nothing was charged.", BookingTimeline.Customer, at: now);

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    public async Task<int> ExpireUnpaidRequestsAsync(CancellationToken cancellationToken = default)
    {
        var cutoff = DateTime.UtcNow.AddMinutes(-UnpaidRequestExpiryMinutes);

        // Every source: admin bookings are created paid now, so an unpaid phone/WhatsApp/offline row is
        // a leftover from the old request flow and, being hidden everywhere, can only be closed here.
        // Ids only (no tracking), so the locked re-read below sees the row as it is now, not a stale tracked copy.
        var candidateIds = await db.Bookings.AsNoTracking()
            .Where(b => (b.BookingStatus == BookingStatus.AwaitingPayment || b.BookingStatus == BookingStatus.Pending)
                     && b.AdvanceAmount == 0
                     && b.RequestedAt < cutoff)
            .Select(b => b.BookingId)
            .ToListAsync(cancellationToken);

        var expired = 0;
        foreach (var bookingId in candidateIds)
        {
            try
            {
                if (await ExpireUnpaidRequestAsync(bookingId, cutoff, cancellationToken))
                {
                    expired++;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One bad row must not stop the rest from expiring.
                logger.LogError(ex, "Could not expire unpaid booking request {BookingId}.", bookingId);
            }
        }

        return expired;
    }

    private async Task<bool> ExpireUnpaidRequestAsync(int bookingId, DateTime cutoff, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            // Same lock as confirm/withdraw: if the admin confirms (or the customer's payment is
            // verified) at this instant, whichever gets the row first wins and the other sees the new status.
            var booking = await db.Bookings
                .FromSqlInterpolated($"SELECT * FROM Bookings WHERE BookingId = {bookingId} FOR UPDATE")
                .SingleOrDefaultAsync(cancellationToken);

            var now = DateTime.UtcNow;
            var paymentInProgress = !string.IsNullOrEmpty(booking?.RazorpayOrderId) && booking.UpdatedAt > now - PaymentInProgressGrace;
            if (booking is null
                || booking.BookingStatus is not (BookingStatus.AwaitingPayment or BookingStatus.Pending)
                || booking.AdvanceAmount != 0
                || booking.RequestedAt >= cutoff
                || paymentInProgress)
            {
                await transaction.RollbackAsync(cancellationToken);
                return false;
            }

            booking.BookingStatus = BookingStatus.Cancelled;
            booking.CancellationReason = UnpaidRequestExpiryReason;
            booking.CancelledAt = now;
            booking.UpdatedAt = now;
            booking.AdminNotes = AppendNote(booking.AdminNotes, $"Cancelled automatically — no payment within {UnpaidRequestExpiryLabel} of the request.");
            BookingTimeline.Add(db, booking, BookingEventType.Cancelled, "Request expired",
                $"No payment was received within {UnpaidRequestExpiryLabel}, so this request was cancelled. Nothing was charged — you're welcome to book again.",
                BookingTimeline.System, at: now);

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
        finally
        {
            // Each booking is its own unit of work — don't carry tracked rows into the next one.
            db.ChangeTracker.Clear();
        }
    }

    public async Task<int> PromoteCompletedBookingsAsync(CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var bookingsToComplete = await db.Bookings
            .Include(b => b.TripDateSlot)
            .Where(b => b.BookingStatus == BookingStatus.Confirmed
                     && (b.TripDateSlot!.EndDate < today || (b.IsCustom && b.CustomEndDate < today)))
            .ToListAsync(cancellationToken);

        if (bookingsToComplete.Count == 0)
        {
            return 0;
        }

        var now = DateTime.UtcNow;
        foreach (var booking in bookingsToComplete)
        {
            booking.BookingStatus = BookingStatus.Completed;
            booking.UpdatedAt = now;
            BookingTimeline.Add(db, booking, BookingEventType.Completed, "Trip completed",
                "Hope you had a great trip with Ghumo Odisha!", BookingTimeline.System, at: now);
        }

        await db.SaveChangesAsync(cancellationToken);
        foreach (var booking in bookingsToComplete)
        {
            await SyncCrmAsync(booking.BookingId, cancellationToken);
        }

        return bookingsToComplete.Count;
    }

    /// <summary>
    /// Mirrors a committed booking change into Admin → CRM (trip interest Booked / Completed / Cancelled).
    /// Best-effort, after the commit: a CRM problem is logged and never undoes or blocks the booking.
    /// </summary>
    private async Task SyncCrmAsync(int bookingId, CancellationToken cancellationToken)
    {
        try
        {
            await CrmBookingSync.SyncAsync(db, bookingId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "CRM update failed for booking {BookingId}; the booking itself is unaffected.", bookingId);
            db.ChangeTracker.Clear();
        }
    }

    // ---------- Helpers ----------

    private static PaymentStatus ComputePaymentStatus(decimal advanceAmount, decimal totalAmount)
    {
        if (advanceAmount <= 0)
        {
            return PaymentStatus.Unpaid;
        }

        return advanceAmount >= totalAmount ? PaymentStatus.Paid : PaymentStatus.AdvancePaid;
    }

    private static string BuildWhatsAppMessage(Booking booking, Trip trip, Customer customer) =>
        $"Hi Ghumo Odisha, I'd like to book {booking.NumberOfSeats} seat(s) for {trip.Title}{(booking.IsCustom ? " on custom dates" : "")} " +
        $"({booking.StartDate:dd MMM yyyy} - {booking.EndDate:dd MMM yyyy}). " +
        $"Total: Rs {booking.TotalAmount:N0}. Booking ID: {booking.Reference}. " +
        $"My name is {customer.Name}, " +
        (customer.PhoneNumber is not null ? $"phone {customer.PhoneNumber}." : $"email {customer.Email}.");

    // ---------- WhatsApp notifications ----------
    //
    // The customer's booking-confirmed notice uses its own approved 9-variable template
    // (WhatsApp:BookingConfirmedTemplateName). Everything else — the organizer's copy, and the
    // customer's notice when that template isn't configured — reuses the two-variable OTP template:
    // variable 1 as a short "who this is for" line, variable 2 packed with the booking summary.
    //
    // These are always best-effort: a WhatsApp failure must never fail a booking request/confirm/cancel.

    // Covers every way a booking becomes Confirmed — the admin's Confirm button (offline payment)
    // and a verified Razorpay advance — since both go through ConfirmBookingAsync.
    private async Task NotifyBookingConfirmedAsync(Booking booking, Trip trip, TripDateSlot slot, Customer customer, CancellationToken cancellationToken)
    {
        BookingConfirmedWhatsAppMessage? details = null;
        try
        {
            details = await BuildBookingConfirmedMessageAsync(booking, trip, slot, customer, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not build booking-confirmed details for booking {BookingId} — customer notices skipped.", booking.BookingId);
        }

        // Email goes to any address on file; best-effort, never throws.
        if (details is not null && bookingEmails is not null)
        {
            await bookingEmails.SendBookingConfirmedAsync(booking, trip, slot, customer, details, cancellationToken);
        }

        // Google-only customers may not have added a mobile number yet — no WhatsApp for them.
        var customerPhone = customer.PhoneNumber;
        var sentDedicatedTemplate = false;
        if (customerPhone is not null && details is not null)
        {
            try
            {
                sentDedicatedTemplate = await whatsApp.SendBookingConfirmedAsync(customerPhone, details, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "WhatsApp notification failed (booking-confirmed/customer) — continuing without blocking the booking operation.");
                sentDedicatedTemplate = true; // Attempted and failed — don't also send the fallback text.
            }
        }

        if (customerPhone is not null && !sentDedicatedTemplate)
        {
            // Dedicated template ("withme") not configured yet — fall back to the shared OTP template.
            // With the single-variable template this whole line is {{1}} in "Hello There, {{1}} See You Soon."
            var balanceNote = booking.RemainingAmount > 0 ? $", balance Rs {booking.RemainingAmount:N0} due before the trip" : ", fully paid";
            var summary = $"Your booking {booking.Reference} is confirmed: {trip.Title}, " +
                          $"{slot.StartDate:dd MMM}-{slot.EndDate:dd MMM}, {booking.NumberOfSeats} seat(s). " +
                          $"Paid Rs {booking.AdvanceAmount:N0}{balanceNote}.";
            await TrySendAsync(customerPhone, customer.Name, summary, "booking-confirmed/customer", cancellationToken);
        }

        if (!string.IsNullOrWhiteSpace(_organizerContact.WhatsAppNumber))
        {
            var customNote = booking.IsCustom ? $" [CUSTOM {slot.StartDate:dd MMM}-{slot.EndDate:dd MMM}, {booking.NumberOfSeats} pax]" : "";
            var adminSummary = $"{booking.Reference}: {customer.Name} ({customer.PhoneNumber ?? customer.Email}) - {trip.Title}{customNote}, " +
                               $"paid Rs {booking.AdvanceAmount:N0}, balance Rs {booking.RemainingAmount:N0}. Status: Confirmed.";
            await TrySendAsync(_organizerContact.WhatsAppNumber, "Booking Confirmed", adminSummary, "booking-confirmed/admin", cancellationToken);
        }
    }

    private const string ToBeSharedText = "Will be shared by our team";

    private async Task<BookingConfirmedWhatsAppMessage> BuildBookingConfirmedMessageAsync(
        Booking booking, Trip trip, TripDateSlot slot, Customer customer, CancellationToken cancellationToken)
    {
        var pickupPoints = await db.PickupPoints.AsNoTracking()
            .Where(p => p.TripId == trip.TripId && !p.IsArchived)
            .OrderBy(p => p.DisplayOrder).ThenBy(p => p.PickupPointId)
            .ToListAsync(cancellationToken);

        // Pickup point = the trip's last pickup point in route order. Reporting time = the earliest
        // pickup time on the trip. Times are free text (the admin form saves "HH:mm"), so anything
        // that doesn't parse as a time is ignored; if none parse, the first point's text is used as-is.
        var lastPickupPoint = pickupPoints.LastOrDefault()?.Location;
        var earliestTime = pickupPoints
            .Select(p => TimeOnly.TryParse(p.Time, CultureInfo.InvariantCulture, out var t) ? t : (TimeOnly?)null)
            .Where(t => t.HasValue)
            .Min();
        var reportingTime = earliestTime?.ToString("h:mm tt", CultureInfo.InvariantCulture)
                            ?? pickupPoints.FirstOrDefault()?.Time;

        var name = string.IsNullOrWhiteSpace(customer.Name) ? "Traveller" : customer.Name.Trim();

        return new BookingConfirmedWhatsAppMessage(
            CustomerName: name,
            TripTitle: trip.Title,
            TravelDate: slot.StartDate.ToString("dd MMM yyyy", CultureInfo.InvariantCulture),
            Passengers: PassengersText(booking),
            Seats: booking.NumberOfSeats.ToString(CultureInfo.InvariantCulture),
            AmountPaid: booking.AdvanceAmount.ToString("#,##0.##", CultureInfo.InvariantCulture),
            BookingReference: $"{booking.Reference}",
            PickupPoint: string.IsNullOrWhiteSpace(lastPickupPoint) ? ToBeSharedText : lastPickupPoint,
            ReportingTime: string.IsNullOrWhiteSpace(reportingTime) ? ToBeSharedText : reportingTime);
    }

    private async Task TrySendAsync(string phoneNumber, string variable1, string variable2, string context, CancellationToken cancellationToken)
    {
        try
        {
            await whatsApp.SendTemplateAsync(phoneNumber, variable1, variable2, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "WhatsApp notification failed ({Context}) — continuing without blocking the booking operation.", context);
        }
    }

    private static string? CoverImageUrl(IEnumerable<TripPhoto> photos) =>
        photos.OrderBy(p => p.DisplayOrder).FirstOrDefault()?.ImageUrl;

    private static BookingResponseDto MapToResponse(Booking booking, Trip trip, TripDateSlot? slot, PickupPoint? pickupPoint,
        bool isOwner, IReadOnlyList<BookingEventDto> timeline, IReadOnlyList<BookingPaymentDto> payments) => new(
        booking.BookingId,
        booking.Reference,
        booking.TripId,
        trip.Title,
        CoverImageUrl(trip.TripPhotos),
        booking.TripDateSlotId,
        slot?.StartDate ?? booking.CustomStartDate ?? booking.RemovedSlotStartDate ?? default,
        slot?.EndDate ?? booking.CustomEndDate ?? booking.RemovedSlotEndDate ?? default,
        pickupPoint?.Location,
        pickupPoint?.Time,
        booking.NumberOfSeats,
        booking.AmountPerPerson,
        booking.TotalAmount,
        booking.AdvanceAmount,
        booking.RemainingAmount,
        booking.BookingStatus,
        booking.PaymentStatus,
        booking.BookingSource,
        booking.CustomerNotes,
        booking.AdminNotes,
        booking.RequestedAt,
        booking.ConfirmedAt,
        booking.CancelledAt,
        slot?.AvailableSeats ?? 0,
        isOwner,
        RoomAllocation.For(booking),
        timeline,
        payments,
        isOwner ? ToCustomerRefund(booking.Refund) : null,
        // Custom-dates packages are priced per group, so no coupon applies to them.
        trip.AllowCoupons && !booking.IsCustom,
        booking.BookingStatus is BookingStatus.AwaitingPayment or BookingStatus.Pending
            ? booking.RequestedAt.AddMinutes(UnpaidRequestExpiryMinutes)
            : null,
        booking.IsCustom,
        CustomDetailsOf(booking));

    /// <summary>A custom-dates booking's length and price breakdown; null for a fixed-departure booking.</summary>
    internal static CustomBookingDetailsDto? CustomDetailsOf(Booking booking) =>
        booking.IsCustom && booking.CustomNights is { } nights
            ? new CustomBookingDetailsDto(nights, nights + 1, CustomDatePricing.DurationLabel(nights),
                booking.CustomPackageTotal ?? 0m, booking.CustomBandMinPersons ?? 0, booking.CustomBandMaxPersons ?? 0, booking.OvernightTravel,
                PackageChoicesOf(booking))
            : null;

    /// <summary>A customized trip's choices (no amounts — safe for the customer); null for band-priced bookings.</summary>
    internal static CustomPackageChoicesDto? PackageChoicesOf(Booking booking) =>
        booking.CustomDeparture is { } departure
            ? new CustomPackageChoicesDto(
                departure,
                booking.CustomDeparturePlace ?? CustomTripBuilderPricing.DepartureLabel(departure, "Destination"),
                booking.CustomTransport,
                CustomTripBuilderService.TransportLabel(departure, booking.CustomTransport, booking.CustomTrainIncluded == true, booking.CustomVehicleName is not null),
                booking.CustomVehicleName,
                booking.CustomTrainIncluded == true,
                booking.CustomStayIncluded == true,
                booking.CustomFoodIncluded == true)
            : null;

    /// <summary>"From Koraput · Local vehicle (7 Seater) · Stay ✓ · Food ✗" for the timeline.</summary>
    private static string PackageSummary(Booking booking)
    {
        var p = PackageChoicesOf(booking)!;
        var vehicle = p.VehicleName is null ? "" : $" ({p.VehicleName})";
        return $"From {p.DeparturePlace} · {p.TransportLabel}{vehicle} · Stay {(p.StayIncluded ? "included" : "not included")} · Food {(p.FoodIncluded ? "included" : "not included")}";
    }

    private static Refunds.Dtos.CustomerRefundDto? ToCustomerRefund(BookingRefund? refund) => refund is null ? null : new(
        refund.Amount, refund.Status, refund.Method, refund.Reference, refund.RequestedAt, refund.InitiatedAt, refund.SettledAt);

    private static AdminBookingListItemDto MapToAdminListItem(Booking booking) => new(
        booking.BookingId,
        booking.Reference,
        booking.CustomerId,
        booking.Customer.Name,
        booking.Customer.PhoneNumber,
        booking.TripId,
        booking.Trip.Title,
        booking.TripDateSlotId,
        booking.StartDate,
        booking.EndDate,
        booking.NumberOfSeats,
        booking.TotalAmount,
        booking.AdvanceAmount,
        booking.BookingStatus,
        booking.PaymentStatus,
        booking.BookingSource,
        booking.RequestedAt,
        booking.IsCustom,
        booking.CustomNights);
}

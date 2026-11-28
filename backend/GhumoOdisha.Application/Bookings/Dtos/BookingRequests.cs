using GhumoOdisha.Domain.Enums;

namespace GhumoOdisha.Application.Bookings.Dtos;

public record CreateBookingRequest(
    int TripId,
    int TripDateSlotId,
    int NumberOfSeats,
    string? CustomerNotes,
    Guid? ClientRequestId = null,
    int? PickupPointId = null,
    bool AgreedToTerms = false,
    /// <summary>Gents and ladies travelling — required from the website (they must add up to <see cref="NumberOfSeats"/>).</summary>
    int? MaleCount = null,
    int? FemaleCount = null);

/// <summary><see cref="Method"/>/<see cref="PaymentReference"/> describe how the advance was received
/// (the admin's offline confirm); a Razorpay payment always records as <see cref="PaymentMethod.Razorpay"/>.</summary>
public record ConfirmBookingRequest(
    decimal AdvanceAmount,
    decimal DiscountAmount = 0,
    string? RazorpayPaymentId = null,
    PaymentMethod? Method = null,
    string? PaymentReference = null);

/// <summary>A later instalment collected offline (cash/UPI/bank) against a confirmed booking.</summary>
public record AddBookingPaymentRequest(
    decimal Amount,
    PaymentMethod Method,
    string? Reference,
    string? Notes,
    DateTime? PaidAt = null);

public record RejectBookingRequest(string? AdminNotes);

/// <summary><see cref="WaiveRefund"/> cancels without refunding anything paid — admin only, and
/// <see cref="Reason"/> is then required.</summary>
public record CancelBookingRequest(string? AdminNotes, bool WaiveRefund = false, string? Reason = null);

/// <summary>Admin change to the seat count of a booking; <see cref="Reason"/> is shown on the timeline.</summary>
public record ChangeSeatsRequest(int NumberOfSeats, string Reason);

public record UpdateGenderCountsRequest(int? MaleCount, int? FemaleCount);

public record TravellerInput(
    int SeatNumber,
    string FullName,
    Gender? Gender,
    int? Age,
    string? AadhaarLast4,
    string? PhoneNumber);

public record UpdateTravellersRequest(IReadOnlyList<TravellerInput> Travellers);

public record CreateManualBookingRequest(
    int? CustomerId,
    string? NewCustomerName,
    string? NewCustomerPhoneNumber,
    string? NewCustomerEmail,
    int TripId,
    /// <summary>The fixed departure — or null for custom dates (CustomNights + CustomStartDate).</summary>
    int? TripDateSlotId,
    int NumberOfSeats,
    decimal AmountPaid,
    PaymentMethod PaymentMethod,
    string? PaymentReference,
    BookingSource BookingSource,
    string? AdminNotes,
    /// <summary>Flat ₹ off the whole booking, given by the admin. The server subtracts it from the trip total it recomputes.</summary>
    decimal DiscountAmount = 0,
    // "Choose your own dates" booked by the organizer: the length and the start (departure) date. The
    // price comes from the trip's stored group-size bands for NumberOfSeats persons.
    int? CustomNights = null,
    DateOnly? CustomStartDate = null,
    int? MaleCount = null,
    int? FemaleCount = null,
    /// <summary>Rooms allotted, chosen by the organizer; null = one room per two travellers.</summary>
    int? Rooms = null);

/// <summary>Customer asks for their booking invoice to be emailed to this address.</summary>
public record EmailInvoiceRequest(string Email);

/// <summary>Admin: move a booking to another of its trip's pickup points (null clears it).</summary>
public record ChangeBookingPickupPointRequest(int? PickupPointId);

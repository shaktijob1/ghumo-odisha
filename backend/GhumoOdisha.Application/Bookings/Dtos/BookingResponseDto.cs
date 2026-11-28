using GhumoOdisha.Domain.Enums;

namespace GhumoOdisha.Application.Bookings.Dtos;

public record BookingResponseDto(
    int BookingId,
    string BookingReference,
    int TripId,
    string TripTitle,
    string? TripCoverImageUrl,
    int? TripDateSlotId,
    DateOnly StartDate,
    DateOnly EndDate,
    string? PickupPointLocation,
    string? PickupPointTime,
    int NumberOfSeats,
    decimal AmountPerPerson,
    decimal TotalAmount,
    decimal AdvanceAmount,
    decimal RemainingAmount,
    BookingStatus BookingStatus,
    PaymentStatus PaymentStatus,
    BookingSource BookingSource,
    string? CustomerNotes,
    string? AdminNotes,
    DateTime RequestedAt,
    DateTime? ConfirmedAt,
    DateTime? CancelledAt,
    int SlotAvailableSeats,
    // False when the caller is a traveller the organizer added to someone else's booking —
    // view-only: paying, cancelling and the invoice stay with the person who booked.
    bool IsOwner,
    int RoomsAllotted,
    IReadOnlyList<BookingEventDto> Timeline,
    // Only for the booking's owner — a linked traveller doesn't see the booker's payment details.
    IReadOnlyList<BookingPaymentDto> Payments,
    // Cancelled bookings with money paid: the refund's progress (owner only).
    Refunds.Dtos.CustomerRefundDto? Refund = null,
    // False when the organizer has switched coupons off for this trip — the payment panel then
    // shows "not applicable" instead of the coupon field (and the API rejects a code anyway).
    bool CouponsAllowed = true,
    // Open (unpaid) checkouts: when the unpaid-request expiry cancels it if it's still not paid.
    DateTime? PaymentDueBy = null,
    // "Choose your own dates" bookings: no departure slot; their length and package price breakdown.
    bool IsCustom = false,
    CustomDates.CustomBookingDetailsDto? Custom = null);

public record CreateBookingResult(BookingResponseDto Booking, string WhatsAppMessage);

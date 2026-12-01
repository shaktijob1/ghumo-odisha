using GhumoOdisha.Domain.Enums;

namespace GhumoOdisha.Domain.Entities;

public class Booking
{
    public int BookingId { get; set; }
    /// <summary>Random customer-facing number, shown as "GO-985676" (see BookingNumbers). Unique.</summary>
    public int BookingNumber { get; set; }
    public string Reference => $"GO-{BookingNumber}";
    public int CustomerId { get; set; }
    public int TripId { get; set; }
    /// <summary>Null only once the departure was deleted — which is allowed when every booking on it
    /// ended without ever being confirmed (rejected / expired / withdrawn). Those keep the dates they
    /// were for in <see cref="RemovedSlotStartDate"/> / <see cref="RemovedSlotEndDate"/>.</summary>
    public int? TripDateSlotId { get; set; }
    public DateOnly? RemovedSlotStartDate { get; set; }
    public DateOnly? RemovedSlotEndDate { get; set; }
    public int? PickupPointId { get; set; }

    // ---- "Choose your own dates" (custom) bookings: no departure slot, no seats taken from one ----
    /// <summary>The group picked its own dates instead of a fixed departure (<see cref="TripDateSlotId"/> stays null).</summary>
    public bool IsCustom { get; set; }
    public DateOnly? CustomStartDate { get; set; }
    /// <summary>Start + <see cref="CustomNights"/>.</summary>
    public DateOnly? CustomEndDate { get; set; }
    public int? CustomNights { get; set; }
    /// <summary>The package price of the group-size band used (split equally → <see cref="AmountPerPerson"/>).</summary>
    public decimal? CustomPackageTotal { get; set; }
    public int? CustomBandMinPersons { get; set; }
    public int? CustomBandMaxPersons { get; set; }

    // ---- "Customize your trip" choices (null on band-priced custom bookings) ----
    public CustomTripDeparture? CustomDeparture { get; set; }
    /// <summary>The departure's place name at booking time ("Bhubaneswar" / "Koraput").</summary>
    public string? CustomDeparturePlace { get; set; }
    /// <summary>Only when <see cref="CustomDeparture"/> is Bhubaneswar.</summary>
    public CustomTripTransport? CustomTransport { get; set; }
    public bool? CustomTrainIncluded { get; set; }
    public bool? CustomStayIncluded { get; set; }
    public bool? CustomFoodIncluded { get; set; }
    /// <summary>The vehicle category assigned ("7 Seater"); null when the group has none (Bhubaneswar by train).</summary>
    public string? CustomVehicleName { get; set; }
    /// <summary>Admin-only JSON of the server's price breakdown at request time — never sent to the customer.</summary>
    public string? CustomPriceBreakdown { get; set; }

    public int NumberOfSeats { get; set; }
    /// <summary>Rooms the organizer set on a manual booking; null = the usual one room per two travellers.</summary>
    public int? RoomsOverride { get; set; }
    public Guid? ClientRequestId { get; set; }
    public decimal AmountPerPerson { get; set; }
    public decimal TotalAmount { get; set; }

    /// <summary>Everything knocked off AmountPerPerson x seats (coupon + plan discounts) at confirm
    /// time — kept so the total can be recomputed if the seat count changes later.</summary>
    public decimal DiscountAmount { get; set; }

    /// <summary>Amount paid so far — always the sum of <see cref="Payments"/>.</summary>
    public decimal AdvanceAmount { get; set; }
    public decimal RemainingAmount { get; set; }
    public BookingStatus BookingStatus { get; set; }
    public PaymentStatus PaymentStatus { get; set; }
    public BookingSource BookingSource { get; set; }
    /// <summary>How many of the seats are male / female travellers — null until the admin records it.</summary>
    public int? MaleCount { get; set; }
    public int? FemaleCount { get; set; }

    public string? CancellationReason { get; set; }

    /// <summary>Cancelled by the admin without refunding what was paid.</summary>
    public bool RefundWaived { get; set; }
    public string? CustomerNotes { get; set; }
    public string? AdminNotes { get; set; }
    public string? RazorpayOrderId { get; set; }
    public string? RazorpayPaymentId { get; set; }
    public string? RazorpayRefundId { get; set; }

    // Set by BookingPaymentService.CreateOrderAsync, consumed by VerifyAndConfirmAsync — so a
    // verified payment always confirms exactly what was quoted/charged at order-creation time,
    // never a plan/coupon re-supplied (and possibly altered) by the client at verify time.
    public decimal? PendingAdvanceAmount { get; set; }
    public decimal? PendingDiscountAmount { get; set; }
    public int? PendingCouponCodeId { get; set; }
    public decimal? PendingCouponDiscountAmount { get; set; }

    /// <summary>"Complete your payment" reminders sent for this unpaid checkout (at most 2).</summary>
    public int PaymentRemindersSent { get; set; }
    public DateTime? LastPaymentReminderAt { get; set; }
    public DateTime RequestedAt { get; set; }
    public DateTime? ConfirmedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Customer Customer { get; set; } = null!;
    public Trip Trip { get; set; } = null!;
    public TripDateSlot? TripDateSlot { get; set; }
    public PickupPoint? PickupPoint { get; set; }

    /// <summary>Travel dates — from the loaded slot, the group's own (custom) dates, or the kept copy once the slot was deleted.</summary>
    public DateOnly StartDate => TripDateSlot?.StartDate ?? CustomStartDate ?? RemovedSlotStartDate ?? default;
    public DateOnly EndDate => TripDateSlot?.EndDate ?? CustomEndDate ?? RemovedSlotEndDate ?? default;

    /// <summary>Overnight journey both ways (leave on the start night, back on the end morning) — the two road nights aren't trip nights.</summary>
    public bool OvernightTravel => TripDateSlot?.OvernightTravel
        ?? (IsCustom && CustomStartDate is { } s && CustomEndDate is { } e && e.DayNumber - s.DayNumber > CustomNights);
    public ICollection<BookingPayment> Payments { get; set; } = new List<BookingPayment>();
    public ICollection<BookingTraveller> Travellers { get; set; } = new List<BookingTraveller>();
    public ICollection<BookingEvent> Events { get; set; } = new List<BookingEvent>();
    public BookingRefund? Refund { get; set; }
    public ICollection<BookingPaymentOrder> PaymentOrders { get; set; } = new List<BookingPaymentOrder>();
}

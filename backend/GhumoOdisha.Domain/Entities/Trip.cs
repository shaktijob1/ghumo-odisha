using GhumoOdisha.Domain.Enums;

namespace GhumoOdisha.Domain.Entities;

public class Trip
{
    public int TripId { get; set; }
    public string Title { get; set; } = null!;
    public string Description { get; set; } = null!;
    public decimal AmountPerPerson { get; set; }
    public bool IncludesBreakfast { get; set; }
    public bool IncludesLunch { get; set; }
    public bool IncludesDinner { get; set; }
    public bool IncludesStay { get; set; }
    public bool IncludesCoordinator { get; set; }
    public bool IncludesAcVehicle { get; set; }
    public bool IncludesPushbackVehicle { get; set; }
    public bool IncludesCamping { get; set; }
    public bool IncludesBonfire { get; set; }
    public bool IncludesMusicalNight { get; set; }
    public bool IncludesSwimmingPool { get; set; }

    /// <summary>Whether customers may apply a coupon code when booking this trip. Enforced when the payment order is created.</summary>
    public bool AllowCoupons { get; set; } = true;
    public TripStatus Status { get; set; }

    /// <summary>Open, or marked Booked / Closed by the admin — see <see cref="TripBookingState"/>.</summary>
    public TripBookingState BookingState { get; set; }

    /// <summary>
    /// Days / nights as the admin states them ("2 Days / 2 Nights" for a night departure). Null =
    /// counted from each departure's dates (end − start + 1 days, one night fewer).
    /// </summary>
    public int? DurationDays { get; set; }
    public int? DurationNights { get; set; }

    /// <summary>The home page filter chips this trip appears under (Pool Party, Beach…).</summary>
    public TripCategory Categories { get; set; }
    public string? ItineraryPdfUrl { get; set; }

    /// <summary>
    /// Every place the trip visits ("Jirang Monastery", "Gandahati Waterfall"), one per line. Shown on
    /// the trip page and matched by the site search, so a trip is found by any place it covers.
    /// </summary>
    public string? PlacesCovered { get; set; }

    /// <summary>The admin's "About this trip" card (tagline, chips, perfect-for, safety note) as JSON. Null = defaults.</summary>
    public string? AboutContent { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public ICollection<TripPhoto> TripPhotos { get; set; } = new List<TripPhoto>();
    public ICollection<TripHighlight> TripHighlights { get; set; } = new List<TripHighlight>();
    public ICollection<RoomPhoto> RoomPhotos { get; set; } = new List<RoomPhoto>();
    public ICollection<VehiclePhoto> VehiclePhotos { get; set; } = new List<VehiclePhoto>();
    public ICollection<PickupPoint> PickupPoints { get; set; } = new List<PickupPoint>();
    public ICollection<ItineraryDay> ItineraryDays { get; set; } = new List<ItineraryDay>();
    public ICollection<TripDateSlot> TripDateSlots { get; set; } = new List<TripDateSlot>();
    /// <summary>
    /// "Choose your own dates" with an overnight journey both ways: the picked start date is the night
    /// the group leaves Bhubaneswar, and the travel nights there and back aren't counted — 1 night from
    /// the 10th runs 10 → 13 (trip days 11 and 12).
    /// </summary>
    public bool CustomDatesOvernightTravel { get; set; }

    /// <summary>"Choose your own dates" lengths and their group-size prices (none = not offered).</summary>
    public ICollection<TripCustomDuration> CustomDurations { get; set; } = new List<TripCustomDuration>();

    /// <summary>"Customize your trip" pricing for own dates (null = not set up; bands are used).</summary>
    public TripCustomBuilder? CustomBuilder { get; set; }
    public ICollection<TripCustomVehicle> CustomVehicles { get; set; } = new List<TripCustomVehicle>();
    public ICollection<Booking> Bookings { get; set; } = new List<Booking>();
    public ICollection<Destination> Destinations { get; set; } = new List<Destination>();
}

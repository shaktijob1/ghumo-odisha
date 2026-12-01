namespace GhumoOdisha.Application.CustomDates;

public record CustomPriceBandDto(int MinPersons, int MaxPersons, decimal TotalPrice);

public record CustomDurationDto(int Nights, int Days, string Label, int MinPersons, int MaxPersons, IReadOnlyList<CustomPriceBandDto> Bands);

/// <summary>Trip page: what the "Choose your own dates" option offers. Display only — the API prices every booking itself.</summary>
public record CustomDateOptionsDto(
    int MinLeadDays,
    DateOnly EarliestStartDate,
    DateOnly LatestStartDate,
    decimal AdvancePerPerson,
    IReadOnlyList<CustomDurationDto> Durations,
    // Overnight journey both ways: the start date is the night the group leaves Bhubaneswar and
    // the return is the morning after the last trip day (end = start + nights + 2).
    bool OvernightTravel = false,
    // Set when the trip prices own dates with "Customize your trip" (departure, transport, stay,
    // food) instead of the group-size bands — Durations then carry no bands.
    CustomBuilderOptionsDto? Builder = null);

/// <summary>Admin → Trip → Custom dates pricing.</summary>
public record AdminCustomPricingDto(
    IReadOnlyList<int> SupportedNights,
    IReadOnlyList<CustomDurationDto> Durations,
    IReadOnlyList<string> Warnings,
    bool OvernightTravel = false);

public record SaveCustomDurationRequest(int Nights, IReadOnlyList<CustomPriceBandDto> Bands);

/// <summary>Replaces the trip's whole custom-dates pricing; an empty list switches custom dates off.</summary>
/// <param name="OvernightTravel">First and last nights are travel nights (not counted): 1 night from the 10th runs 10 → 13.</param>
public record SaveCustomPricingRequest(IReadOnlyList<SaveCustomDurationRequest> Durations, bool OvernightTravel = false);

/// <summary>
/// Customer: book the trip on their own dates. Only the choices travel from the browser — never a
/// price; the API looks the price up from the stored bands.
/// </summary>
public record CreateCustomBookingRequest(
    int TripId,
    int Nights,
    DateOnly StartDate,
    int MaleCount,
    int FemaleCount,
    int? PickupPointId,
    bool AgreedToTerms,
    Guid? ClientRequestId = null,
    string? CustomerNotes = null,
    // Required when the trip uses "Customize your trip": the group's choices (never a price).
    CustomTripChoiceDto? Package = null);

/// <summary>A custom booking's length and price breakdown, for My Bookings and the admin.</summary>
public record CustomBookingDetailsDto(
    int Nights,
    int Days,
    string DurationLabel,
    decimal PackageTotal,
    int BandMinPersons,
    int BandMaxPersons,
    // Left Bhubaneswar the night of the start date and back the morning of the end date.
    bool OvernightTravel = false,
    // "Customize your trip" bookings: what the group chose (no amounts). Null for band-priced ones.
    CustomPackageChoicesDto? Package = null);

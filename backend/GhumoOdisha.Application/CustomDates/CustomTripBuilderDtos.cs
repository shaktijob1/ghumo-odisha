using GhumoOdisha.Domain.Enums;

namespace GhumoOdisha.Application.CustomDates;

// ---------- Customer (trip page) — never any rate or breakdown ----------

/// <summary>A vehicle category as the customer sees it: name, seats and example models. No price.</summary>
public record CustomBuilderVehicleDto(string Name, int MaxPassengers, IReadOnlyList<string> Examples);

/// <summary>Trip page: "Customize your trip" is on — what to ask the group.</summary>
public record CustomBuilderOptionsDto(
    string DestinationName,
    int MinPersons,
    int MaxPersons,
    IReadOnlyList<CustomBuilderVehicleDto> Vehicles,
    // False = every group starts from Bhubaneswar (no "where are you starting from?" question).
    bool AllowDestinationStart = false);

/// <summary>The group's choices. Transport is for a Bhubaneswar start; IncludeTrain for a destination start.</summary>
public record CustomTripChoiceDto(
    CustomTripDeparture Departure,
    CustomTripTransport? Transport,
    bool IncludeTrain,
    bool IncludeStay,
    bool IncludeFood);

public record CustomTripQuoteRequest(int Nights, int Persons, CustomTripChoiceDto Choice);

/// <summary>Live price for the trip page — the total only (with per person / pay now / balance), never its parts.</summary>
public record CustomTripQuoteDto(
    int Persons,
    int Nights,
    int Days,
    string DurationLabel,
    decimal PerPersonPrice,
    decimal TotalAmount,
    decimal PayNow,
    decimal Balance,
    CustomBuilderVehicleDto? Vehicle,
    int Rooms);

/// <summary>What a customized booking includes — safe for the customer (no amounts).</summary>
public record CustomPackageChoicesDto(
    CustomTripDeparture Departure,
    string DeparturePlace,
    CustomTripTransport? Transport,
    string TransportLabel,
    string? VehicleName,
    bool TrainIncluded,
    bool StayIncluded,
    bool FoodIncluded);

// ---------- Admin ----------

public record AdminCustomVehicleDto(string Name, int MaxPassengers, string? Examples, decimal PriceFromBhubaneswar, decimal PriceFromDestination);

/// <summary>Stay, food and the agency charge — one set shared by every trip.</summary>
public record CustomTripRatesDto(
    decimal AgencyChargePerPerson,
    decimal StayPricePerPersonPerNight,
    decimal FoodPricePerPersonPerDay);

/// <summary>
/// Admin → Trip → Customize your trip: this trip's own settings and vehicles, plus (read along) the
/// shared <see cref="Rates"/>. <see cref="IsSaved"/> false = not set up yet (the defaults are shown).
/// </summary>
public record AdminCustomBuilderDto(
    bool IsSaved,
    bool IsEnabled,
    string DestinationName,
    int MinNights,
    int MaxNights,
    int MinPersons,
    decimal TrainTicketPrice,
    bool TrainTicketPerPerson,
    bool AddLocalVehicleWithTrain,
    IReadOnlyList<AdminCustomVehicleDto> Vehicles,
    IReadOnlyList<int> SupportedNights,
    bool AllowDestinationStart,
    CustomTripRatesDto Rates);

/// <summary>One trip's settings and vehicles. Stay / food / agency are saved separately, for all trips.</summary>
public record SaveCustomBuilderRequest(
    bool IsEnabled,
    string DestinationName,
    int MinNights,
    int MaxNights,
    int MinPersons,
    decimal TrainTicketPrice,
    bool TrainTicketPerPerson,
    bool AddLocalVehicleWithTrain,
    IReadOnlyList<AdminCustomVehicleDto> Vehicles,
    // Groups may also start at the destination (Koraput); off = Bhubaneswar only.
    bool AllowDestinationStart = false);

/// <summary>Admin-only: where a customized booking's money goes, as worked out when it was requested.</summary>
public record CustomPackageBreakdownDto(
    decimal Vehicle,
    decimal Train,
    decimal Stay,
    decimal Food,
    decimal Agency,
    decimal Rounding,
    int Rooms,
    int Nights,
    int Days);

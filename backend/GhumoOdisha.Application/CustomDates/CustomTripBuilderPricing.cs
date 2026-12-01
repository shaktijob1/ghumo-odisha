using GhumoOdisha.Application.Exceptions;
using GhumoOdisha.Domain.Enums;

namespace GhumoOdisha.Application.CustomDates;

/// <summary>A trip's stored "Customize your trip" rates (see TripCustomBuilder).</summary>
public sealed record BuilderSettings(
    string DestinationName,
    int MinNights,
    int MaxNights,
    int MinPersons,
    decimal AgencyChargePerPerson,
    decimal TrainTicketPrice,
    bool TrainTicketPerPerson,
    bool AddLocalVehicleWithTrain,
    decimal StayPricePerPersonPerNight,
    decimal FoodPricePerPersonPerDay,
    bool AllowDestinationStart);

public sealed record BuilderVehicle(string Name, int MaxPassengers, string? Examples, decimal PriceFromBhubaneswar, decimal PriceFromDestination);

/// <summary>What the customer picked. <see cref="Transport"/> applies to Bhubaneswar, <see cref="IncludeTrain"/> to the destination.</summary>
public sealed record BuilderChoice(CustomTripDeparture Departure, CustomTripTransport? Transport, bool IncludeTrain, bool IncludeStay, bool IncludeFood);

/// <summary>Where the money goes — admin only, never sent to the customer.</summary>
public sealed record BuilderBreakdown(decimal Vehicle, decimal Train, decimal Stay, decimal Food, decimal Agency, decimal Rounding, int Rooms, int Nights, int Days);

public sealed record BuilderQuote(
    int Persons,
    int Nights,
    int Days,
    int Rooms,
    /// <summary>The vehicle the group gets; null for Bhubaneswar by train (unless the local vehicle is added).</summary>
    BuilderVehicle? Vehicle,
    bool TrainIncluded,
    /// <summary>Vehicle/train + stay + food + agency charge, before the per-person rounding.</summary>
    decimal PackageTotal,
    decimal PerPersonPrice,
    decimal TotalAmount,
    decimal PayNow,
    decimal Balance,
    BuilderBreakdown Breakdown);

/// <summary>
/// "Customize your trip" pricing — always computed here, on the server:
///   vehicle  = smallest category that fits the group, priced for where the group starts
///              (Bhubaneswar by train: no vehicle — the train fare replaces it)
///   train    = train fare (once per group, or per traveller if the admin says so) — nothing when
///              the group books its own train tickets (still no Bhubaneswar vehicle)
///   stay     = travellers × rate × nights   (per person — never per room)
///   food     = travellers × rate × days     days = nights + 1
///   (rooms are still worked out — one per two travellers — but only to show the group, not to price)
///   agency   = travellers × agency charge
///   package  = vehicle + train + stay + food + agency
///   per person = ceil(package ÷ travellers); total = per person × travellers (same as band pricing)
/// The customer only ever sees the total (and per person / pay now / balance), never the parts.
/// </summary>
public static class CustomTripBuilderPricing
{
    public const string Bhubaneswar = "Bhubaneswar";

    /// <summary>Largest group the vehicles can carry (0 when none are set up).</summary>
    public static int MaxPersons(IReadOnlyCollection<BuilderVehicle> vehicles) => vehicles.Count == 0 ? 0 : vehicles.Max(v => v.MaxPassengers);

    /// <summary>The smallest vehicle whose capacity covers the whole group (null when none fits).</summary>
    public static BuilderVehicle? Recommend(IReadOnlyCollection<BuilderVehicle> vehicles, int persons) =>
        persons < 1 ? null : vehicles.Where(v => v.MaxPassengers >= persons).OrderBy(v => v.MaxPassengers).FirstOrDefault();

    /// <summary>Rooms shown to the group — the site's usual one per two travellers (5 → 2). Not used for the price.</summary>
    public static int Rooms(int persons) => Bookings.RoomAllocation.ForSeats(persons);

    /// <summary>Overnight road travel only applies to a group leaving from Bhubaneswar.</summary>
    public static bool UsesOvernightTravel(bool tripOvernightTravel, CustomTripDeparture departure) =>
        tripOvernightTravel && departure == CustomTripDeparture.Bhubaneswar;

    public static string DepartureLabel(CustomTripDeparture departure, string destinationName) =>
        departure == CustomTripDeparture.Bhubaneswar ? Bhubaneswar : destinationName;

    /// <summary>Prices the group's choices; throws a clear validation error for anything that can't be booked.</summary>
    public static BuilderQuote Quote(BuilderSettings settings, IReadOnlyCollection<BuilderVehicle> vehicles, int nights, int persons,
        BuilderChoice choice, decimal advancePerPerson)
    {
        if (vehicles.Count == 0)
        {
            throw new ValidationAppException(["Customized trips aren't set up for this trip yet. Please contact us."]);
        }

        if (nights < settings.MinNights || nights > settings.MaxNights)
        {
            throw new ValidationAppException([$"{CustomDatePricing.DurationLabel(nights)} isn't offered for this trip."]);
        }

        var maxPersons = MaxPersons(vehicles);
        if (persons < Math.Max(1, settings.MinPersons))
        {
            throw new ValidationAppException([$"A customized trip needs at least {Math.Max(1, settings.MinPersons)} traveller{(settings.MinPersons == 1 ? "" : "s")}."]);
        }

        if (persons > maxPersons)
        {
            throw new ValidationAppException([$"For a group of more than {maxPersons}, please contact the Ghumo Odisha team for a customized group quotation."]);
        }

        if (!Enum.IsDefined(choice.Departure))
        {
            throw new ValidationAppException(["Please choose where you're starting from."]);
        }

        if (choice.Departure == CustomTripDeparture.Destination && !settings.AllowDestinationStart)
        {
            throw new ValidationAppException(["This trip starts from Bhubaneswar."]);
        }

        decimal vehicleCost;
        BuilderVehicle? vehicle;
        bool trainIncluded;
        if (choice.Departure == CustomTripDeparture.Bhubaneswar)
        {
            if (choice.Transport is not { } transport || !Enum.IsDefined(transport))
            {
                throw new ValidationAppException(["Please choose train or a private vehicle from Bhubaneswar."]);
            }

            // By train: we book the tickets (fare charged), or the group books its own (no fare).
            trainIncluded = transport == CustomTripTransport.Train;
            if (transport is CustomTripTransport.Train or CustomTripTransport.OwnTrain)
            {
                // Travelling by train replaces the Bhubaneswar vehicle package — never both.
                vehicle = settings.AddLocalVehicleWithTrain ? Recommend(vehicles, persons) : null;
                vehicleCost = vehicle?.PriceFromDestination ?? 0m;
            }
            else
            {
                vehicle = Recommend(vehicles, persons);
                vehicleCost = vehicle!.PriceFromBhubaneswar;
            }
        }
        else
        {
            if (choice.Transport is not null)
            {
                throw new ValidationAppException([$"Starting from {settings.DestinationName}, the local vehicle is included — choose only whether train tickets are needed."]);
            }

            trainIncluded = choice.IncludeTrain;
            vehicle = Recommend(vehicles, persons);
            vehicleCost = vehicle!.PriceFromDestination;
        }

        var days = nights + 1;
        var rooms = Rooms(persons);
        var train = trainIncluded ? (settings.TrainTicketPerPerson ? settings.TrainTicketPrice * persons : settings.TrainTicketPrice) : 0m;
        var stay = choice.IncludeStay ? persons * settings.StayPricePerPersonPerNight * nights : 0m;
        var food = choice.IncludeFood ? persons * settings.FoodPricePerPersonPerDay * days : 0m;
        var agency = persons * settings.AgencyChargePerPerson;

        var package = vehicleCost + train + stay + food + agency;
        if (package <= 0)
        {
            throw new ValidationAppException(["This trip can't be priced yet. Please contact us."]);
        }

        var perPerson = CustomDatePricing.PerPerson(package, persons);
        var total = perPerson * persons;
        var payNow = Math.Min(advancePerPerson * persons, total);
        return new BuilderQuote(persons, nights, days, rooms, vehicle, trainIncluded, package, perPerson, total, payNow, total - payNow,
            new BuilderBreakdown(vehicleCost, train, stay, food, agency, total - package, rooms, nights, days));
    }

    /// <summary>Problems with the stay / food / agency rates shared by every trip.</summary>
    public static IReadOnlyList<string> ValidateRates(decimal agencyChargePerPerson, decimal stayPricePerPersonPerNight, decimal foodPricePerPersonPerDay)
    {
        const decimal maxAmount = 99_99_999m;
        var errors = new List<string>();
        foreach (var (label, amount) in new[]
                 {
                     ("Agency charge per person", agencyChargePerPerson),
                     ("Stay price per person per night", stayPricePerPersonPerNight),
                     ("Food price per person per day", foodPricePerPersonPerDay),
                 })
        {
            if (amount is < 0 or > maxAmount)
                errors.Add($"{label} must be between ₹0 and ₹99,99,999.");
        }

        return errors;
    }

    /// <summary>Problems that make the admin's rates unusable (nothing is saved).</summary>
    public static IReadOnlyList<string> Validate(BuilderSettings s, IReadOnlyCollection<BuilderVehicle> vehicles)
    {
        const decimal maxAmount = 99_99_999m;
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(s.DestinationName) || s.DestinationName.Trim().Length > 60)
            errors.Add("Enter the destination's name (e.g. Koraput), up to 60 characters.");
        if (s.MinNights < CustomDatePricing.SupportedNights.Min() || s.MaxNights > CustomDatePricing.SupportedNights.Max() || s.MaxNights < s.MinNights)
            errors.Add($"Trip lengths must be between {CustomDatePricing.SupportedNights.Min()} and {CustomDatePricing.SupportedNights.Max()} nights.");
        if (s.MinPersons < 1)
            errors.Add("The smallest group must be at least 1 traveller.");
        if (s.TrainTicketPrice is < 0 or > maxAmount)
            errors.Add("Train ticket price must be between ₹0 and ₹99,99,999.");
        errors.AddRange(ValidateRates(s.AgencyChargePerPerson, s.StayPricePerPersonPerNight, s.FoodPricePerPersonPerDay));

        if (vehicles.Count == 0)
        {
            errors.Add("Add at least one vehicle.");
            return errors;
        }

        foreach (var v in vehicles)
        {
            var name = string.IsNullOrWhiteSpace(v.Name) ? "A vehicle" : v.Name.Trim();
            if (string.IsNullOrWhiteSpace(v.Name) || v.Name.Trim().Length > 60)
                errors.Add("Every vehicle needs a name, up to 60 characters.");
            if (v.Examples?.Trim().Length > 200)
                errors.Add($"{name}: examples can be up to 200 characters.");
            if (v.MaxPassengers is < 1 or > 100)
                errors.Add($"{name}: maximum passengers must be between 1 and 100.");
            if (v.PriceFromBhubaneswar is <= 0 or > maxAmount)
                errors.Add($"{name}: the Bhubaneswar price must be between ₹1 and ₹99,99,999.");
            // The destination price is only charged when groups may start there, or Bhubaneswar-by-train adds the local vehicle.
            if (s.AllowDestinationStart || s.AddLocalVehicleWithTrain
                    ? v.PriceFromDestination is <= 0 or > maxAmount
                    : v.PriceFromDestination is < 0 or > maxAmount)
                errors.Add($"{name}: the {s.DestinationName?.Trim()} price must be between ₹1 and ₹99,99,999.");
        }

        foreach (var dup in vehicles.GroupBy(v => v.MaxPassengers).Where(g => g.Count() > 1))
            errors.Add($"Two vehicles carry up to {dup.Key} — each vehicle needs a different capacity.");

        if (s.MinPersons > MaxPersons(vehicles))
            errors.Add($"The smallest group ({s.MinPersons}) is bigger than the largest vehicle ({MaxPersons(vehicles)}).");

        return errors;
    }
}

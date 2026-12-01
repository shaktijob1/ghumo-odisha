using System.Text.Json;
using GhumoOdisha.Application.Common;
using GhumoOdisha.Application.Exceptions;
using GhumoOdisha.Application.Payments;
using GhumoOdisha.Domain.Entities;
using GhumoOdisha.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GhumoOdisha.Application.CustomDates;

public interface ICustomTripBuilderService
{
    Task<AdminCustomBuilderDto> GetAdminAsync(int tripId, CancellationToken cancellationToken = default);

    /// <summary>One trip's settings and vehicles (the shared stay / food / agency rates are untouched).</summary>
    Task<AdminCustomBuilderDto> SaveAsync(int tripId, SaveCustomBuilderRequest request, CancellationToken cancellationToken = default);

    /// <summary>Stay, food and the agency charge — the same for every trip.</summary>
    Task<CustomTripRatesDto> GetRatesAsync(CancellationToken cancellationToken = default);
    Task<CustomTripRatesDto> SaveRatesAsync(CustomTripRatesDto request, CancellationToken cancellationToken = default);

    /// <summary>Trip page live price: the total for these choices, worked out from the stored rates.</summary>
    Task<CustomTripQuoteDto> QuoteAsync(int tripId, CustomTripQuoteRequest request, CancellationToken cancellationToken = default);
}

/// <summary>A trip's enabled builder rates and vehicles, as the pricing needs them.</summary>
public sealed record BuilderPricing(BuilderSettings Settings, IReadOnlyList<BuilderVehicle> Vehicles);

public class CustomTripBuilderService(IGhumoOdishaDbContext db) : ICustomTripBuilderService
{
    /// <summary>
    /// Starting values. Stay / food / agency apply to every trip until the admin changes them. The
    /// vehicle prices are Koraput's — other trips need their own Bhubaneswar prices before they're
    /// switched on. Nothing is charged until a trip is saved with its switch on.
    /// </summary>
    public static class Defaults
    {
        public const int MinNights = 1;
        public const int MaxNights = 3;
        public const int MinPersons = 1;
        public const decimal AgencyChargePerPerson = 500m;
        public const decimal TrainTicketPrice = 3_000m;
        // Per traveller per night (₹1,400 a room shared by two = ₹700 each).
        public const decimal StayPricePerPersonPerNight = 700m;
        public const decimal FoodPricePerPersonPerDay = 600m;

        public static CustomTripRatesDto Rates { get; } = new(AgencyChargePerPerson, StayPricePerPersonPerNight, FoodPricePerPersonPerDay);

        public static IReadOnlyList<AdminCustomVehicleDto> Vehicles { get; } =
        [
            new("5 Seater", 4, "Swift, Dzire, Hyundai Exter", 22_000m, 10_000m),
            new("7 Seater", 6, "Toyota Innova, Scorpio, Mahindra TUV 300", 24_000m, 15_000m),
            new("13 Seater AC Traveller", 12, "AC Tempo Traveller, Comfortable pushback seats, Spacious luggage space", 35_000m, 25_000m),
            new("17 Seater AC Traveller", 16, "AC Tempo Traveller, Comfortable pushback seats, Spacious luggage space", 45_000m, 30_000m),
        ];
    }

    private static readonly JsonSerializerOptions BreakdownJson = new(JsonSerializerDefaults.Web);

    public async Task<AdminCustomBuilderDto> GetAdminAsync(int tripId, CancellationToken cancellationToken = default)
    {
        var trip = await db.Trips.AsNoTracking()
            .Where(t => t.TripId == tripId)
            .Select(t => new { t.Title, Destination = t.Destinations.Select(d => d.Name).FirstOrDefault() })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("Trip not found.");

        var rates = await LoadRatesAsync(db, cancellationToken);
        var saved = await db.TripCustomBuilders.AsNoTracking().FirstOrDefaultAsync(b => b.TripId == tripId, cancellationToken);
        var vehicles = await db.TripCustomVehicles.AsNoTracking()
            .Where(v => v.TripId == tripId)
            .OrderBy(v => v.MaxPassengers)
            .Select(v => new AdminCustomVehicleDto(v.Name, v.MaxPassengers, v.Examples, v.PriceFromBhubaneswar, v.PriceFromDestination))
            .ToListAsync(cancellationToken);

        if (saved is null)
        {
            // Only Koraput has people joining directly at the destination; every other trip starts from Bhubaneswar.
            var isKoraput = IsKoraput(trip.Title) || IsKoraput(trip.Destination);
            return new AdminCustomBuilderDto(false, false, isKoraput ? "Koraput" : trip.Destination ?? trip.Title,
                Defaults.MinNights, Defaults.MaxNights, Defaults.MinPersons, Defaults.TrainTicketPrice, false, false,
                vehicles.Count > 0 ? vehicles : Defaults.Vehicles, CustomDatePricing.SupportedNights, isKoraput, rates);
        }

        return new AdminCustomBuilderDto(true, saved.IsEnabled, saved.DestinationName, saved.MinNights, saved.MaxNights, saved.MinPersons,
            saved.TrainTicketPrice, saved.TrainTicketPerPerson, saved.AddLocalVehicleWithTrain, vehicles, CustomDatePricing.SupportedNights,
            saved.AllowDestinationStart, rates);
    }

    public async Task<AdminCustomBuilderDto> SaveAsync(int tripId, SaveCustomBuilderRequest request, CancellationToken cancellationToken = default)
    {
        var tripExists = await db.Trips.AnyAsync(t => t.TripId == tripId, cancellationToken);
        if (!tripExists)
        {
            throw new NotFoundException("Trip not found.");
        }

        var vehicles = (request.Vehicles ?? [])
            .Select(v => new BuilderVehicle(v.Name?.Trim() ?? "", v.MaxPassengers, string.IsNullOrWhiteSpace(v.Examples) ? null : v.Examples.Trim(),
                decimal.Round(v.PriceFromBhubaneswar, 2), decimal.Round(v.PriceFromDestination, 2)))
            .ToList();
        var settings = ToSettings(request, await LoadRatesAsync(db, cancellationToken));
        var errors = CustomTripBuilderPricing.Validate(settings, vehicles);
        if (errors.Count > 0)
        {
            throw new ValidationAppException(errors);
        }

        var now = DateTime.UtcNow;
        var row = await db.TripCustomBuilders.FirstOrDefaultAsync(b => b.TripId == tripId, cancellationToken);
        if (row is null)
        {
            row = new TripCustomBuilder { TripId = tripId, CreatedAt = now };
            db.TripCustomBuilders.Add(row);
        }

        row.IsEnabled = request.IsEnabled;
        row.DestinationName = settings.DestinationName;
        row.AllowDestinationStart = settings.AllowDestinationStart;
        row.MinNights = settings.MinNights;
        row.MaxNights = settings.MaxNights;
        row.MinPersons = settings.MinPersons;
        row.TrainTicketPrice = settings.TrainTicketPrice;
        row.TrainTicketPerPerson = settings.TrainTicketPerPerson;
        row.AddLocalVehicleWithTrain = settings.AddLocalVehicleWithTrain;
        row.UpdatedAt = now;

        // Vehicles are replaced as a set: the editor always sends the trip's whole list.
        db.TripCustomVehicles.RemoveRange(await db.TripCustomVehicles.Where(v => v.TripId == tripId).ToListAsync(cancellationToken));
        var order = 0;
        foreach (var v in vehicles.OrderBy(v => v.MaxPassengers))
        {
            db.TripCustomVehicles.Add(new TripCustomVehicle
            {
                TripId = tripId,
                Name = v.Name,
                MaxPassengers = v.MaxPassengers,
                Examples = v.Examples,
                PriceFromBhubaneswar = v.PriceFromBhubaneswar,
                PriceFromDestination = v.PriceFromDestination,
                SortOrder = order++,
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        return await GetAdminAsync(tripId, cancellationToken);
    }

    public Task<CustomTripRatesDto> GetRatesAsync(CancellationToken cancellationToken = default) => LoadRatesAsync(db, cancellationToken);

    public async Task<CustomTripRatesDto> SaveRatesAsync(CustomTripRatesDto request, CancellationToken cancellationToken = default)
    {
        var rates = new CustomTripRatesDto(
            decimal.Round(request.AgencyChargePerPerson, 2),
            decimal.Round(request.StayPricePerPersonPerNight, 2),
            decimal.Round(request.FoodPricePerPersonPerDay, 2));
        var errors = CustomTripBuilderPricing.ValidateRates(rates.AgencyChargePerPerson, rates.StayPricePerPersonPerNight, rates.FoodPricePerPersonPerDay);
        if (errors.Count > 0)
        {
            throw new ValidationAppException(errors);
        }

        var row = await db.CustomTripRates.OrderBy(r => r.CustomTripRatesId).FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            row = new CustomTripRates();
            db.CustomTripRates.Add(row);
        }

        row.AgencyChargePerPerson = rates.AgencyChargePerPerson;
        row.StayPricePerPersonPerNight = rates.StayPricePerPersonPerNight;
        row.FoodPricePerPersonPerDay = rates.FoodPricePerPersonPerDay;
        row.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return rates;
    }

    public async Task<CustomTripQuoteDto> QuoteAsync(int tripId, CustomTripQuoteRequest request, CancellationToken cancellationToken = default)
    {
        var tripOpen = await db.Trips.AnyAsync(t => t.TripId == tripId && t.Status == TripStatus.Active, cancellationToken);
        if (!tripOpen)
        {
            throw new NotFoundException("Trip not found.");
        }

        var pricing = await LoadEnabledAsync(db, tripId, cancellationToken)
            ?? throw new ValidationAppException(["Customized trips aren't available for this trip."]);
        if (request.Choice is null)
        {
            throw new ValidationAppException(["Please choose where you're starting from."]);
        }

        var quote = CustomTripBuilderPricing.Quote(pricing.Settings, pricing.Vehicles, request.Nights, request.Persons,
            ToChoice(request.Choice), BookingPaymentService.PerSeatAdvanceAmount);
        return new CustomTripQuoteDto(quote.Persons, quote.Nights, quote.Days, CustomDatePricing.DurationLabel(quote.Nights),
            quote.PerPersonPrice, quote.TotalAmount, quote.PayNow, quote.Balance,
            quote.Vehicle is null ? null : ToCustomerVehicle(quote.Vehicle), quote.Rooms);
    }

    /// <summary>The shared stay / food / agency rates (the defaults until the admin saves them).</summary>
    public static async Task<CustomTripRatesDto> LoadRatesAsync(IGhumoOdishaDbContext db, CancellationToken cancellationToken)
    {
        var row = await db.CustomTripRates.AsNoTracking().OrderBy(r => r.CustomTripRatesId).FirstOrDefaultAsync(cancellationToken);
        return row is null
            ? Defaults.Rates
            : new CustomTripRatesDto(row.AgencyChargePerPerson, row.StayPricePerPersonPerNight, row.FoodPricePerPersonPerDay);
    }

    /// <summary>The trip's builder settings (with the shared rates) when it's switched on and has vehicles; null otherwise (bands apply).</summary>
    public static async Task<BuilderPricing?> LoadEnabledAsync(IGhumoOdishaDbContext db, int tripId, CancellationToken cancellationToken)
    {
        var row = await db.TripCustomBuilders.AsNoTracking().FirstOrDefaultAsync(b => b.TripId == tripId && b.IsEnabled, cancellationToken);
        if (row is null)
        {
            return null;
        }

        var vehicles = await db.TripCustomVehicles.AsNoTracking()
            .Where(v => v.TripId == tripId)
            .OrderBy(v => v.MaxPassengers)
            .Select(v => new BuilderVehicle(v.Name, v.MaxPassengers, v.Examples, v.PriceFromBhubaneswar, v.PriceFromDestination))
            .ToListAsync(cancellationToken);
        if (vehicles.Count == 0)
        {
            return null;
        }

        var rates = await LoadRatesAsync(db, cancellationToken);
        return new BuilderPricing(new BuilderSettings(row.DestinationName, row.MinNights, row.MaxNights, row.MinPersons,
            rates.AgencyChargePerPerson, row.TrainTicketPrice, row.TrainTicketPerPerson, row.AddLocalVehicleWithTrain,
            rates.StayPricePerPersonPerNight, rates.FoodPricePerPersonPerDay, row.AllowDestinationStart), vehicles);
    }

    public static CustomBuilderOptionsDto ToOptions(BuilderPricing pricing) => new(
        pricing.Settings.DestinationName,
        Math.Max(1, pricing.Settings.MinPersons),
        CustomTripBuilderPricing.MaxPersons(pricing.Vehicles),
        pricing.Vehicles.Select(ToCustomerVehicle).ToList(),
        pricing.Settings.AllowDestinationStart);

    private static bool IsKoraput(string? name) => name?.Contains("Koraput", StringComparison.OrdinalIgnoreCase) == true;

    public static BuilderChoice ToChoice(CustomTripChoiceDto c) => new(c.Departure, c.Transport, c.IncludeTrain, c.IncludeStay, c.IncludeFood);

    public static CustomBuilderVehicleDto ToCustomerVehicle(BuilderVehicle v) => new(
        v.Name, v.MaxPassengers,
        (v.Examples ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    public static string SerializeBreakdown(BuilderBreakdown b) => JsonSerializer.Serialize(b, BreakdownJson);

    public static CustomPackageBreakdownDto? ReadBreakdown(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            var b = JsonSerializer.Deserialize<BuilderBreakdown>(json, BreakdownJson);
            return b is null ? null : new CustomPackageBreakdownDto(b.Vehicle, b.Train, b.Stay, b.Food, b.Agency, b.Rounding, b.Rooms, b.Nights, b.Days);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>"Train", "Private vehicle", "Local vehicle + train"… for the customer and the admin.</summary>
    public static string TransportLabel(CustomTripDeparture departure, CustomTripTransport? transport, bool trainIncluded, bool hasVehicle) =>
        departure == CustomTripDeparture.Bhubaneswar
            ? transport switch
            {
                CustomTripTransport.Train => hasVehicle ? "Train + local vehicle" : "Train",
                CustomTripTransport.OwnTrain => hasVehicle ? "Train (own tickets) + local vehicle" : "Train (own tickets)",
                _ => "Private vehicle",
            }
            : trainIncluded ? "Local vehicle + train tickets" : "Local vehicle";

    private static BuilderSettings ToSettings(SaveCustomBuilderRequest r, CustomTripRatesDto rates) => new(
        r.DestinationName?.Trim() ?? "",
        r.MinNights,
        r.MaxNights,
        r.MinPersons,
        rates.AgencyChargePerPerson,
        decimal.Round(r.TrainTicketPrice, 2),
        r.TrainTicketPerPerson,
        r.AddLocalVehicleWithTrain,
        rates.StayPricePerPersonPerNight,
        rates.FoodPricePerPersonPerDay,
        r.AllowDestinationStart);
}

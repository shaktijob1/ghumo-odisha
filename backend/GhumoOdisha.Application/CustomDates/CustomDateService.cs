using GhumoOdisha.Application.Common;
using GhumoOdisha.Application.Exceptions;
using GhumoOdisha.Application.Payments;
using GhumoOdisha.Domain.Entities;
using GhumoOdisha.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GhumoOdisha.Application.CustomDates;

public interface ICustomDateService
{
    /// <summary>Trip page: the lengths, prices and date window on offer (no durations = option hidden).</summary>
    Task<CustomDateOptionsDto> GetOptionsAsync(int tripId, CancellationToken cancellationToken = default);
    Task<AdminCustomPricingDto> GetAdminPricingAsync(int tripId, CancellationToken cancellationToken = default);
    Task<AdminCustomPricingDto> SavePricingAsync(int tripId, SaveCustomPricingRequest request, CancellationToken cancellationToken = default);
}

public class CustomDateService(IGhumoOdishaDbContext db, IOptions<CustomBookingOptions> options) : ICustomDateService
{
    private readonly CustomBookingOptions _options = options.Value;

    public async Task<CustomDateOptionsDto> GetOptionsAsync(int tripId, CancellationToken cancellationToken = default)
    {
        var tripOpen = await db.Trips.AnyAsync(t => t.TripId == tripId && t.Status == TripStatus.Active, cancellationToken);
        if (!tripOpen)
        {
            throw new NotFoundException("Trip not found.");
        }

        var (earliest, latest) = StartDateWindow(_options);
        var overnight = await db.Trips.Where(t => t.TripId == tripId).Select(t => t.CustomDatesOvernightTravel).FirstAsync(cancellationToken);

        // "Customize your trip" replaces the bands for the website when it's switched on.
        var builder = await CustomTripBuilderService.LoadEnabledAsync(db, tripId, cancellationToken);
        if (builder is not null)
        {
            var options = CustomTripBuilderService.ToOptions(builder);
            var lengths = Enumerable.Range(builder.Settings.MinNights, builder.Settings.MaxNights - builder.Settings.MinNights + 1)
                .Select(n => new CustomDurationDto(n, n + 1, CustomDatePricing.DurationLabel(n), options.MinPersons, options.MaxPersons, []))
                .ToList();
            return new CustomDateOptionsDto(_options.MinLeadDays, earliest, latest, BookingPaymentService.PerSeatAdvanceAmount, lengths, overnight, options);
        }

        var durations = await LoadDurationsAsync(tripId, cancellationToken);
        return new CustomDateOptionsDto(_options.MinLeadDays, earliest, latest, BookingPaymentService.PerSeatAdvanceAmount, durations, overnight);
    }

    public async Task<AdminCustomPricingDto> GetAdminPricingAsync(int tripId, CancellationToken cancellationToken = default)
    {
        var overnight = await db.Trips.Where(t => t.TripId == tripId).Select(t => (bool?)t.CustomDatesOvernightTravel).FirstOrDefaultAsync(cancellationToken)
            ?? throw new NotFoundException("Trip not found.");

        var durations = await LoadDurationsAsync(tripId, cancellationToken);
        return new AdminCustomPricingDto(CustomDatePricing.SupportedNights, durations, WarningsFor(durations), overnight);
    }

    public async Task<AdminCustomPricingDto> SavePricingAsync(int tripId, SaveCustomPricingRequest request, CancellationToken cancellationToken = default)
    {
        var trip = await db.Trips
            .Include(t => t.CustomDurations).ThenInclude(d => d.PriceBands)
            .FirstOrDefaultAsync(t => t.TripId == tripId, cancellationToken)
            ?? throw new NotFoundException("Trip not found.");

        var errors = new List<string>();
        var requested = request.Durations ?? [];
        foreach (var group in requested.GroupBy(d => d.Nights).Where(g => g.Count() > 1))
        {
            errors.Add($"{CustomDatePricing.DurationLabel(group.Key)} is listed more than once.");
        }

        foreach (var d in requested)
        {
            if (!CustomDatePricing.SupportedNights.Contains(d.Nights))
            {
                errors.Add($"{d.Nights} night(s) isn't an offered length — choose 1, 2 or 3 nights.");
                continue;
            }

            errors.AddRange(CustomDatePricing.ValidateBands(ToBands(d.Bands ?? []), CustomDatePricing.DurationLabel(d.Nights)));
        }

        if (errors.Count > 0)
        {
            throw new ValidationAppException(errors);
        }

        // Replace everything: the editor always sends the trip's whole custom-dates pricing.
        var now = DateTime.UtcNow;
        db.TripCustomDurations.RemoveRange(trip.CustomDurations);
        foreach (var d in requested.OrderBy(d => d.Nights))
        {
            db.TripCustomDurations.Add(new TripCustomDuration
            {
                TripId = tripId,
                Nights = d.Nights,
                CreatedAt = now,
                UpdatedAt = now,
                PriceBands = d.Bands.OrderBy(b => b.MinPersons)
                    .Select(b => new TripCustomPriceBand { MinPersons = b.MinPersons, MaxPersons = b.MaxPersons, TotalPrice = decimal.Round(b.TotalPrice, 2) })
                    .ToList(),
            });
        }

        trip.CustomDatesOvernightTravel = request.OvernightTravel;
        trip.UpdatedAt = now;
        await db.SaveChangesAsync(cancellationToken);
        return await GetAdminPricingAsync(tripId, cancellationToken);
    }

    /// <summary>First and last start date a customer may pick (India calendar).</summary>
    public static (DateOnly Earliest, DateOnly Latest) StartDateWindow(CustomBookingOptions options)
    {
        var today = TripCalendar.Today();
        return (today.AddDays(options.MinLeadDays), today.AddDays(options.MaxAdvanceDays));
    }

    internal static IReadOnlyList<PriceBand> ToBands(IEnumerable<CustomPriceBandDto> bands) =>
        bands.Select(b => new PriceBand(b.MinPersons, b.MaxPersons, b.TotalPrice)).ToList();

    private async Task<IReadOnlyList<CustomDurationDto>> LoadDurationsAsync(int tripId, CancellationToken cancellationToken)
    {
        var rows = await db.TripCustomDurations.AsNoTracking()
            .Where(d => d.TripId == tripId)
            .Include(d => d.PriceBands)
            .OrderBy(d => d.Nights)
            .ToListAsync(cancellationToken);

        return rows.Where(d => d.PriceBands.Count > 0).Select(d =>
        {
            var bands = d.PriceBands.OrderBy(b => b.MinPersons).Select(b => new CustomPriceBandDto(b.MinPersons, b.MaxPersons, b.TotalPrice)).ToList();
            return new CustomDurationDto(d.Nights, d.Nights + 1, CustomDatePricing.DurationLabel(d.Nights),
                bands.Min(b => b.MinPersons), bands.Max(b => b.MaxPersons), bands);
        }).ToList();
    }

    private static IReadOnlyList<string> WarningsFor(IEnumerable<CustomDurationDto> durations) =>
        durations.SelectMany(d => CustomDatePricing.Warnings(ToBands(d.Bands), d.Label)).ToList();
}

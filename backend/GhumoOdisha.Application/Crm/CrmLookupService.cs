using GhumoOdisha.Application.Common;
using GhumoOdisha.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GhumoOdisha.Application.Crm;

/// <summary>A trip in a CRM dropdown — just what's needed to pick it (no bookings or revenue).</summary>
public record CrmTripOptionDto(int TripId, string Title, decimal AmountPerPerson, TripStatus Status);

/// <summary>A departure in a CRM dropdown: its dates, seats left and today's price (no campaign stats).</summary>
public record CrmDepartureOptionDto(int TripDateSlotId, int TripId, DateOnly StartDate, DateOnly EndDate, int AvailableSeats, decimal CurrentPrice, bool OvernightTravel,
    bool IsEarlyBird, DateOnly? EarlyBirdEndsOn);

/// <summary>
/// Trip / departure pickers for the CRM pages. Open to CRM agents (the full trip and departure screens,
/// with their booking counts and revenue, stay admin-only).
/// </summary>
public interface ICrmLookupService
{
    Task<IReadOnlyList<CrmTripOptionDto>> GetTripsAsync(bool activeOnly, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CrmDepartureOptionDto>> GetDeparturesAsync(int tripId, bool includePast, CancellationToken cancellationToken = default);
}

public class CrmLookupService(IGhumoOdishaDbContext db) : ICrmLookupService
{
    public async Task<IReadOnlyList<CrmTripOptionDto>> GetTripsAsync(bool activeOnly, CancellationToken cancellationToken = default) =>
        await db.Trips.AsNoTracking()
            .Where(t => !activeOnly || t.Status == TripStatus.Active)
            .OrderBy(t => t.Title)
            .Select(t => new CrmTripOptionDto(t.TripId, t.Title, t.AmountPerPerson, t.Status))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<CrmDepartureOptionDto>> GetDeparturesAsync(int tripId, bool includePast, CancellationToken cancellationToken = default)
    {
        var trip = await db.Trips.AsNoTracking().FirstOrDefaultAsync(t => t.TripId == tripId, cancellationToken);
        if (trip is null)
        {
            return [];
        }

        var today = TripCalendar.Today();
        var slots = await db.TripDateSlots.AsNoTracking()
            .Where(s => s.TripId == tripId && (includePast || s.StartDate >= today))
            .OrderBy(s => s.StartDate)
            .ToListAsync(cancellationToken);

        return slots.Select(s => new CrmDepartureOptionDto(s.TripDateSlotId, s.TripId, s.StartDate, s.EndDate, s.AvailableSeats,
            SlotPricing.PricePerPerson(trip, s, today), s.OvernightTravel, SlotPricing.IsEarlyBird(s, today), s.EarlyBirdEndsOn)).ToList();
    }
}

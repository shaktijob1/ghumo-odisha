using GhumoOdisha.Application.Common;
using GhumoOdisha.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace GhumoOdisha.Application.Bookings;

/// <summary>One recent booking for the home page ticker — first name + last initial only, never a phone or full name.</summary>
public record RecentBookingDto(string Name, string? City, int TripId, string TripTitle, int Persons, DateTime BookedAt);

/// <summary>Home page "live" numbers: travellers booked overall / this month, and the latest bookings.</summary>
public record SocialProofDto(int TotalTravellers, int TravellersThisMonth, int TripsRun, IReadOnlyList<RecentBookingDto> Recent);

public interface ISocialProofService
{
    Task<SocialProofDto> GetAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Real booking numbers for the home page (confirmed and completed bookings only — never requests,
/// cancellations or refunds). Names are shortened to "Priya S." so no customer can be identified.
/// </summary>
public class SocialProofService(IGhumoOdishaDbContext db) : ISocialProofService
{
    private const int RecentCount = 10;
    private static readonly TimeSpan RecentWindow = TimeSpan.FromDays(30);

    public async Task<SocialProofDto> GetAsync(CancellationToken cancellationToken = default)
    {
        var booked = db.Bookings.AsNoTracking()
            .Where(b => b.BookingStatus == BookingStatus.Confirmed || b.BookingStatus == BookingStatus.Completed);

        var total = await booked.SumAsync(b => (int?)b.NumberOfSeats, cancellationToken) ?? 0;

        var today = TripCalendar.Today();
        var monthStartUtc = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddHours(-5.5);
        var thisMonth = await booked.Where(b => b.ConfirmedAt >= monthStartUtc).SumAsync(b => (int?)b.NumberOfSeats, cancellationToken) ?? 0;

        var tripsRun = await booked.Where(b => b.BookingStatus == BookingStatus.Completed)
            .Select(b => b.TripDateSlotId ?? -b.BookingId).Distinct().CountAsync(cancellationToken);

        var since = DateTime.UtcNow - RecentWindow;
        var recent = await booked
            .Where(b => b.ConfirmedAt != null && b.ConfirmedAt >= since)
            .OrderByDescending(b => b.ConfirmedAt)
            .Take(RecentCount)
            .Select(b => new { b.Customer.Name, b.Customer.City, b.TripId, b.Trip.Title, b.NumberOfSeats, ConfirmedAt = b.ConfirmedAt!.Value })
            .ToListAsync(cancellationToken);

        return new SocialProofDto(total, thisMonth, tripsRun,
            recent.Select(r => new RecentBookingDto(ShortName(r.Name), Clean(r.City), r.TripId, r.Title, r.NumberOfSeats, r.ConfirmedAt)).ToList());
    }

    /// <summary>"Priya Sahoo" → "Priya S."; empty → "A traveller".</summary>
    public static string ShortName(string? name)
    {
        var parts = (name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return "A traveller";
        var first = Capitalize(parts[0]);
        return parts.Length > 1 ? $"{first} {char.ToUpperInvariant(parts[^1][0])}." : first;
    }

    private static string Capitalize(string word) =>
        word.Length > 20 ? word[..1].ToUpperInvariant() + "." : char.ToUpperInvariant(word[0]) + word[1..].ToLowerInvariant();

    private static string? Clean(string? city) => string.IsNullOrWhiteSpace(city) || city.Length > 40 ? null : city.Trim();
}

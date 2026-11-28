using GhumoOdisha.Domain.Entities;

namespace GhumoOdisha.Application.Trips;

/// <summary>
/// The one place a trip's "4 Days / 3 Nights" is worked out: the admin's own figures when set
/// (a night departure isn't a day of the trip), else counted from the departure's dates.
/// </summary>
public static class TripDuration
{
    /// <summary>
    /// <paramref name="overnightTravel"/>: the group leaves on the night of <paramref name="start"/> and is
    /// back on the morning of <paramref name="end"/>, so those two nights on the road don't count —
    /// 10 Dec → 13 Dec is 2 Days / 1 Night (trip days 11 and 12).
    /// </summary>
    public static (int Days, int Nights) Of(Trip trip, DateOnly start, DateOnly end, bool overnightTravel = false)
    {
        if (trip.DurationDays is { } days && trip.DurationNights is { } nights)
        {
            return (days, nights);
        }

        var calendarNights = end.DayNumber - start.DayNumber;
        var tripNights = overnightTravel ? Math.Max(0, calendarNights - 2) : Math.Max(0, calendarNights);
        return (tripNights + 1, tripNights);
    }

    public static (int Days, int Nights) Of(Trip trip, TripDateSlot slot) => Of(trip, slot.StartDate, slot.EndDate, slot.OvernightTravel);

    /// <summary>"4 Days / 3 Nights" — same wording on the cards, trip page and SEO pages.</summary>
    public static string Label(Trip trip, TripDateSlot slot) => Label(trip, slot.StartDate, slot.EndDate, slot.OvernightTravel);

    public static string Label(Trip trip, DateOnly start, DateOnly end, bool overnightTravel = false)
    {
        var (days, nights) = Of(trip, start, end, overnightTravel);
        return $"{days} {(days == 1 ? "Day" : "Days")} / {nights} {(nights == 1 ? "Night" : "Nights")}";
    }

    /// <summary>The days actually spent on the trip: with overnight travel, the day after leaving to the day before getting back.</summary>
    public static (DateOnly First, DateOnly Last) TripDays(DateOnly start, DateOnly end, bool overnightTravel) =>
        overnightTravel ? (start.AddDays(1), end.AddDays(-1)) : (start, end);
}

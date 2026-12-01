using GhumoOdisha.Application.Trips;
using GhumoOdisha.Application.Trips.Dtos;
using GhumoOdisha.Application.Trips.Validators;
using GhumoOdisha.Domain.Entities;

namespace GhumoOdisha.Tests;

public class TripDurationTests
{
    [Fact]
    public void Duration_IsAlwaysTheDeparturesOwnDates()
    {
        var start = new DateOnly(2026, 11, 16);
        var end = new DateOnly(2026, 11, 19);

        Assert.Equal("4 Days / 3 Nights", TripDuration.Label(new Trip(), start, end));
        Assert.Equal("1 Day / 0 Nights", TripDuration.Label(new Trip(), start, start));

        // The trip-wide Days / Nights never override a departure — it shows what the admin created.
        Assert.Equal("4 Days / 3 Nights", TripDuration.Label(new Trip { DurationDays = 2, DurationNights = 1 }, start, end));

        // A night departure is marked on the departure itself: 16 → 19 with overnight travel = 2 Days / 1 Night.
        Assert.Equal("2 Days / 1 Night", TripDuration.Label(new Trip { DurationDays = 4, DurationNights = 3 }, start, end, overnightTravel: true));
    }

    [Fact]
    public void Departures_OfDifferentLengths_EachShowTheirOwn()
    {
        // One trip, a 1-night and a 2-night departure, with trip-wide figures set to something else.
        var trip = new Trip { DurationDays = 5, DurationNights = 4 };

        Assert.Equal((2, 1), TripDuration.Of(trip, new TripDateSlot { StartDate = new(2026, 12, 4), EndDate = new(2026, 12, 5) }));
        Assert.Equal((3, 2), TripDuration.Of(trip, new TripDateSlot { StartDate = new(2026, 12, 11), EndDate = new(2026, 12, 13) }));
    }

    [Fact]
    public void Validator_NeedsBothOrNeither_AndAtMostOneMoreNightThanDays()
    {
        var v = new CreateTripRequestValidator();
        CreateTripRequest R(int? d, int? n) => new("Trip", "Desc", 1000m, false, false, false, false, false, DurationDays: d, DurationNights: n);

        Assert.True(v.Validate(R(null, null)).IsValid);
        Assert.True(v.Validate(R(2, 2)).IsValid);
        Assert.True(v.Validate(R(2, 3)).IsValid);
        Assert.False(v.Validate(R(2, null)).IsValid);
        Assert.False(v.Validate(R(2, 4)).IsValid);
        Assert.False(v.Validate(R(0, 0)).IsValid);
    }
}

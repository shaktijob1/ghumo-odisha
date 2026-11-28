using GhumoOdisha.Application.CustomDates;
using GhumoOdisha.Application.Exceptions;
using GhumoOdisha.Application.Trips;
using GhumoOdisha.Domain.Entities;

namespace GhumoOdisha.Tests;

/// <summary>
/// "Choose your own dates" pricing: per person = ceil(band total ÷ persons), total = per person × persons,
/// pay now = ₹499 × persons, balance = total − pay now. Pure calculation — no database needed.
/// </summary>
public class CustomDatePricingTests
{
    private const decimal BookingAmount = 499m;

    // Daringbadi 1 Night / 2 Days sample pricing: 2–6 persons ₹40,000, 7–12 persons ₹46,000.
    private static readonly PriceBand[] OneNight =
    [
        new(2, 6, 40_000m),
        new(7, 12, 46_000m),
    ];

    [Theory]
    // persons, per person, total, band total
    [InlineData(2, 20_000, 40_000, 40_000)]
    [InlineData(3, 13_334, 40_002, 40_000)]   // 40,000 ÷ 3 = 13,333.33 → rounded UP
    [InlineData(6, 6_667, 40_002, 40_000)]    // 6,666.67 → 6,667
    [InlineData(7, 6_572, 46_004, 46_000)]    // band B: 6,571.43 → 6,572
    [InlineData(8, 5_750, 46_000, 46_000)]    // divides exactly
    [InlineData(12, 3_834, 46_008, 46_000)]   // 3,833.33 → 3,834
    public void Quote_SplitsTheBandTotal_RoundingUpToTheRupee(int persons, decimal perPerson, decimal total, decimal bandTotal)
    {
        var quote = CustomDatePricing.Quote(OneNight, persons, BookingAmount);

        Assert.Equal(perPerson, quote.PerPersonPrice);
        Assert.Equal(total, quote.TotalAmount);
        Assert.Equal(bandTotal, quote.PackageTotal);
        Assert.Equal(perPerson * persons, quote.TotalAmount);
        Assert.Equal(BookingAmount * persons, quote.PayNow);
        Assert.Equal(total - BookingAmount * persons, quote.Balance);
    }

    [Theory]
    [InlineData(2, 2, 6)]
    [InlineData(6, 2, 6)]
    [InlineData(7, 7, 12)]
    [InlineData(12, 7, 12)]
    public void Quote_UsesTheBandTheGroupFallsIn(int persons, int bandMin, int bandMax)
    {
        var quote = CustomDatePricing.Quote(OneNight, persons, BookingAmount);

        Assert.Equal(bandMin, quote.BandMinPersons);
        Assert.Equal(bandMax, quote.BandMaxPersons);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(13)]
    [InlineData(0)]
    [InlineData(-2)]
    public void Quote_OutsideTwoToTwelve_IsRejectedWithAClearMessage(int persons)
    {
        var ex = Assert.Throws<ValidationAppException>(() => CustomDatePricing.Quote(OneNight, persons, BookingAmount));

        var message = Assert.Single(ex.Errors);
        Assert.Contains(persons < 2 ? "at least 2 travellers" : "larger group", message);
        Assert.DoesNotContain("2–12", message);
    }

    [Fact]
    public void Quote_WithNoBands_IsRejected()
    {
        Assert.Throws<ValidationAppException>(() => CustomDatePricing.Quote([], 4, BookingAmount));
    }

    [Fact]
    public void Quote_PayNowNeverExceedsTheTotal()
    {
        var quote = CustomDatePricing.Quote([new PriceBand(2, 6, 600m)], 2, BookingAmount);

        Assert.Equal(600m, quote.TotalAmount);
        Assert.Equal(600m, quote.PayNow);
        Assert.Equal(0m, quote.Balance);
    }

    [Fact]
    public void Warnings_None_WhenPerPersonPriceFallsAsTheGroupGrows()
    {
        // 46,000 ÷ 7 = 6,571 < 40,000 ÷ 6 = 6,667 — fine.
        Assert.Empty(CustomDatePricing.Warnings(OneNight, "1 Night / 2 Days"));
    }

    [Fact]
    public void Warnings_FlagsAPerPersonPriceRiseFromSixToSeven()
    {
        // Daringbadi 3 Nights / 4 Days sample: 82,000 ÷ 7 = 11,714 > 70,000 ÷ 6 = 11,667.
        var warning = Assert.Single(CustomDatePricing.Warnings([new(2, 6, 70_000m), new(7, 12, 82_000m)], "3 Nights / 4 Days"));

        Assert.Contains("goes UP when the group grows from 6 to 7", warning);
        Assert.Contains("₹11,715", warning);
        Assert.Contains("₹11,667", warning);
    }

    [Theory]
    // Leave Bhubaneswar on the night of the 10th: 1 night → back on the 13th (trip days 11, 12).
    [InlineData(1, true, 13)]
    [InlineData(2, true, 14)]
    [InlineData(3, true, 15)]
    // Same-day start: 1 night from the 10th ends on the 11th.
    [InlineData(1, false, 11)]
    [InlineData(3, false, 13)]
    public void EndDate_SkipsTheTravelNightsWithOvernightTravel(int nights, bool overnight, int endDay)
    {
        Assert.Equal(new DateOnly(2026, 12, endDay), CustomDatePricing.EndDate(new DateOnly(2026, 12, 10), nights, overnight));
    }

    [Theory]
    // 10 → 13 with overnight travel is 2 Days / 1 Night; without it, 4 Days / 3 Nights.
    [InlineData(13, true, 2, 1)]
    [InlineData(14, true, 3, 2)]
    [InlineData(13, false, 4, 3)]
    [InlineData(10, false, 1, 0)]
    public void TripDuration_DoesNotCountTheRoadNights(int endDay, bool overnight, int days, int nights)
    {
        var trip = new Trip { Title = "t", Description = "d" };
        var slot = new TripDateSlot { StartDate = new DateOnly(2026, 12, 10), EndDate = new DateOnly(2026, 12, endDay), OvernightTravel = overnight };

        Assert.Equal((days, nights), TripDuration.Of(trip, slot));
        Assert.Equal(overnight ? (new DateOnly(2026, 12, 11), new DateOnly(2026, 12, endDay - 1)) : (slot.StartDate, slot.EndDate),
            TripDuration.TripDays(slot.StartDate, slot.EndDate, overnight));
    }

    [Fact]
    public void ValidateBands_RejectsOverlapsAndGaps()
    {
        Assert.Contains(CustomDatePricing.ValidateBands([new(2, 6, 1m), new(6, 12, 1m)], "x"), e => e.Contains("overlap"));
        Assert.Contains(CustomDatePricing.ValidateBands([new(2, 5, 1m), new(7, 12, 1m)], "x"), e => e.Contains("close the gap"));
        Assert.Empty(CustomDatePricing.ValidateBands(OneNight, "x"));
    }
}

using System.Globalization;
using GhumoOdisha.Application.Exceptions;

namespace GhumoOdisha.Application.CustomDates;

/// <summary>One group-size band: a group of MinPersons–MaxPersons pays TotalPrice for the whole package.</summary>
public sealed record PriceBand(int MinPersons, int MaxPersons, decimal TotalPrice);

/// <summary>What a custom-dates group pays — always computed here, on the server, from stored bands.</summary>
public sealed record CustomQuote(
    int Persons,
    decimal PerPersonPrice,
    decimal TotalAmount,
    decimal PackageTotal,
    int BandMinPersons,
    int BandMaxPersons,
    decimal PayNow,
    decimal Balance);

/// <summary>
/// "Choose your own dates" pricing. Each trip + length has group-size bands holding a TOTAL package
/// price; the group splits it equally:
///   per person = ceil(band total ÷ persons)   (e.g. ₹40,000 ÷ 3 = ₹13,334)
///   total      = per person × persons
///   pay now    = booking amount (₹499) × persons, never more than the total
///   balance    = total − pay now
/// The Angular page mirrors this for its live summary only; the API recomputes it for every booking.
/// </summary>
public static class CustomDatePricing
{
    /// <summary>The lengths a trip can offer, in nights (1 Night / 2 Days … 3 Nights / 4 Days).</summary>
    public static readonly IReadOnlyList<int> SupportedNights = [1, 2, 3];

    public static decimal PerPerson(decimal packageTotal, int persons) => Math.Ceiling(packageTotal / persons);

    /// <summary>
    /// Return date for a start date and length. With overnight travel the start is the night the group
    /// leaves and the two road nights aren't counted: 1 night from the 10th → back on the 13th.
    /// </summary>
    public static DateOnly EndDate(DateOnly start, int nights, bool overnightTravel) =>
        start.AddDays(nights + (overnightTravel ? 2 : 0));

    public static string DurationLabel(int nights) =>
        $"{nights} Night{(nights == 1 ? "" : "s")} / {nights + 1} Days";

    /// <summary>Smallest and largest group the bands cover (null when there are none).</summary>
    public static (int Min, int Max)? GroupRange(IReadOnlyCollection<PriceBand> bands) =>
        bands.Count == 0 ? null : (bands.Min(b => b.MinPersons), bands.Max(b => b.MaxPersons));

    /// <summary>Prices a group; throws a clear validation error for a group size no band covers.</summary>
    public static CustomQuote Quote(IReadOnlyCollection<PriceBand> bands, int persons, decimal advancePerPerson)
    {
        var range = GroupRange(bands)
            ?? throw new ValidationAppException(["Custom dates aren't available for this trip length."]);

        if (persons < range.Min || persons > range.Max)
        {
            throw new ValidationAppException([
                persons < range.Min
                    ? $"A private trip needs at least {range.Min} travellers."
                    : "For a larger group, please message us on WhatsApp and we'll plan it with you."]);
        }

        var band = bands.FirstOrDefault(b => persons >= b.MinPersons && persons <= b.MaxPersons)
            ?? throw new ValidationAppException([$"There's no custom-dates price for a group of {persons} yet. Please contact us."]);

        var perPerson = PerPerson(band.TotalPrice, persons);
        var total = perPerson * persons;
        var payNow = Math.Min(advancePerPerson * persons, total);
        return new CustomQuote(persons, perPerson, total, band.TotalPrice, band.MinPersons, band.MaxPersons, payNow, total - payNow);
    }

    /// <summary>Problems that make a set of bands unusable (shown to the admin; nothing is saved).</summary>
    public static IReadOnlyList<string> ValidateBands(IReadOnlyCollection<PriceBand> bands, string label)
    {
        var errors = new List<string>();
        if (bands.Count == 0)
        {
            errors.Add($"{label}: add at least one group-size band.");
            return errors;
        }

        foreach (var b in bands)
        {
            if (b.MinPersons < 1 || b.MaxPersons < b.MinPersons)
                errors.Add($"{label}: {b.MinPersons}–{b.MaxPersons} persons isn't a valid range.");
            if (b.TotalPrice <= 0 || b.TotalPrice > 99_99_999m)
                errors.Add($"{label}: the {b.MinPersons}–{b.MaxPersons} band needs a total price between ₹1 and ₹99,99,999.");
        }

        var sorted = bands.OrderBy(b => b.MinPersons).ToList();
        for (var i = 1; i < sorted.Count; i++)
        {
            if (sorted[i].MinPersons <= sorted[i - 1].MaxPersons)
                errors.Add($"{label}: bands {sorted[i - 1].MinPersons}–{sorted[i - 1].MaxPersons} and {sorted[i].MinPersons}–{sorted[i].MaxPersons} overlap.");
            else if (sorted[i].MinPersons != sorted[i - 1].MaxPersons + 1)
                errors.Add($"{label}: no band covers {sorted[i - 1].MaxPersons + 1}–{sorted[i].MinPersons - 1} persons — close the gap.");
        }

        return errors;
    }

    /// <summary>
    /// Warns when a bigger group would pay MORE per person than the largest group of the band below
    /// (e.g. 7–12 total ÷ 7 above 2–6 total ÷ 6): the price per person jumps up as the group grows.
    /// </summary>
    public static IReadOnlyList<string> Warnings(IReadOnlyCollection<PriceBand> bands, string label)
    {
        var warnings = new List<string>();
        var sorted = bands.OrderBy(b => b.MinPersons).ToList();
        for (var i = 1; i < sorted.Count; i++)
        {
            var lower = sorted[i - 1];
            var upper = sorted[i];
            if (upper.TotalPrice / upper.MinPersons > lower.TotalPrice / lower.MaxPersons)
            {
                warnings.Add(
                    $"{label}: a group of {upper.MinPersons} pays {Rupees(PerPerson(upper.TotalPrice, upper.MinPersons))} each, " +
                    $"more than a group of {lower.MaxPersons} ({Rupees(PerPerson(lower.TotalPrice, lower.MaxPersons))} each) — " +
                    $"the price per person goes UP when the group grows from {lower.MaxPersons} to {upper.MinPersons}.");
            }
        }

        return warnings;
    }

    private static string Rupees(decimal amount) => "₹" + amount.ToString("#,##0", CultureInfo.GetCultureInfo("en-IN"));
}

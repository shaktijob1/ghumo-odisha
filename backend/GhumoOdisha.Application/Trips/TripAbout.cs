using System.Text.Json;
using GhumoOdisha.Application.Trips.Dtos;

namespace GhumoOdisha.Application.Trips;

/// <summary>Reads and writes a trip's "About this trip" card, stored as JSON in <c>Trip.AboutContent</c>.</summary>
public static class TripAbout
{
    /// <summary>Icon keys the trip page can draw. Anything else is saved as "star".</summary>
    public static readonly IReadOnlySet<string> Icons = new HashSet<string>(StringComparer.Ordinal)
    {
        "users", "user", "friends", "pool", "music", "trees", "mountain", "beach", "waterfall", "fire",
        "tent", "food", "coffee", "bed", "bus", "camera", "heart", "shield", "star", "sparkle", "temple"
    };

    public static readonly TripAboutDto Empty = new(null, [], [], null, null, null, true);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static TripAboutDto Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Empty;
        try
        {
            return JsonSerializer.Deserialize<TripAboutDto>(json, Json) is { } about
                ? about with { Tags = about.Tags ?? [], PerfectFor = about.PerfectFor ?? [] }
                : Empty;
        }
        catch (JsonException)
        {
            return Empty;
        }
    }

    /// <summary>Trims every field, drops empty chips, maps unknown icons to "star". Null when nothing is set.</summary>
    public static string? Serialize(TripAboutDto about)
    {
        var clean = new TripAboutDto(
            Text(about.Tagline),
            Chips(about.Tags),
            Chips(about.PerfectFor),
            Text(about.SafetyTitle),
            Text(about.SafetyText),
            Text(about.ClosingLine),
            about.ShowCoordinators);

        var nothingSet = clean.Tagline is null && clean.SafetyTitle is null && clean.SafetyText is null && clean.ClosingLine is null
            && clean.Tags.Count == 0 && clean.PerfectFor.Count == 0 && clean.ShowCoordinators;
        return nothingSet ? null : JsonSerializer.Serialize(clean, Json);
    }

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static IReadOnlyList<TripAboutTagDto> Chips(IReadOnlyList<TripAboutTagDto>? chips) =>
        (chips ?? [])
            .Where(c => !string.IsNullOrWhiteSpace(c.Label))
            .Select(c => new TripAboutTagDto(Icons.Contains(c.Icon ?? "") ? c.Icon! : "star", c.Label.Trim()))
            .ToList();
}

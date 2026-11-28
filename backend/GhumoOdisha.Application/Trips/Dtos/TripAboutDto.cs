namespace GhumoOdisha.Application.Trips.Dtos;

/// <summary>One chip on the trip page's "About this trip" card — an icon key (see <see cref="TripAbout.Icons"/>) and a label.</summary>
public record TripAboutTagDto(string Icon, string Label);

/// <summary>
/// The admin's own "About this trip" card, shown under the trip's key facts. Every part is optional:
/// with nothing set, the page shows the description, chips built from the trip's inclusions, and the
/// coordinator tags.
/// </summary>
/// <param name="Tagline">One line under the heading ("A weekend escape to the Kashmir of Odisha…").</param>
/// <param name="Tags">Highlight chips ("Strangers meetup", "Pool party"). Empty = built from the inclusions.</param>
/// <param name="PerfectFor">"Perfect for" tiles ("Solo travellers", "Friend groups").</param>
/// <param name="SafetyTitle">Heading of the safety note ("A safe, respectful group").</param>
/// <param name="SafetyText">Body of the safety note. The note is shown only when this is set.</param>
/// <param name="ClosingLine">Closing quote ("Come as strangers, leave as friends").</param>
/// <param name="ShowCoordinators">Show the "Lady coordinator · Gents coordinator" tags.</param>
public record TripAboutDto(
    string? Tagline,
    IReadOnlyList<TripAboutTagDto> Tags,
    IReadOnlyList<TripAboutTagDto> PerfectFor,
    string? SafetyTitle,
    string? SafetyText,
    string? ClosingLine,
    bool ShowCoordinators = true);

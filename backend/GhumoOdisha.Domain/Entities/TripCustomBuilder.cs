namespace GhumoOdisha.Domain.Entities;

/// <summary>
/// "Customize your trip" pricing for a trip's own-dates bookings (one row per trip, keyed by TripId).
/// When <see cref="IsEnabled"/>, a group's price is built from its choices instead of the group-size
/// bands: the trip's own vehicle (by group size) or train fare, plus the stay, food and agency
/// charge shared by every trip (<see cref="CustomTripRates"/>). Bookings are always priced on the
/// server from what's stored.
/// </summary>
public class TripCustomBuilder
{
    public int TripId { get; set; }
    public bool IsEnabled { get; set; }

    /// <summary>The trip's destination ("Koraput", "Puri") — used in headings, and as the second starting place when allowed.</summary>
    public string DestinationName { get; set; } = string.Empty;

    /// <summary>
    /// Groups may also start at the destination itself (Koraput, where people join directly). Off = every
    /// group starts from Bhubaneswar and isn't asked where they start.
    /// </summary>
    public bool AllowDestinationStart { get; set; }

    /// <summary>Lengths offered: <see cref="MinNights"/>…<see cref="MaxNights"/> nights.</summary>
    public int MinNights { get; set; }
    public int MaxNights { get; set; }

    /// <summary>Smallest group allowed. The largest is the biggest vehicle's capacity.</summary>
    public int MinPersons { get; set; }

    /// <summary>The train fare for this trip's route (Bhubaneswar → destination).</summary>
    public decimal TrainTicketPrice { get; set; }

    /// <summary>True = <see cref="TrainTicketPrice"/> is per traveller; false = one amount for the whole group.</summary>
    public bool TrainTicketPerPerson { get; set; }

    /// <summary>
    /// Bhubaneswar + train: also charge the destination's local vehicle (by group size). Off = the
    /// train fare replaces every vehicle price.
    /// </summary>
    public bool AddLocalVehicleWithTrain { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Trip Trip { get; set; } = null!;
}

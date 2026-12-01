namespace GhumoOdisha.Domain.Entities;

/// <summary>
/// A vehicle category the trip builder can assign ("13 Seater AC Traveller", up to 12 travellers).
/// The group always gets the smallest category that fits everyone; its price depends on where the
/// group starts.
/// </summary>
public class TripCustomVehicle
{
    public int TripCustomVehicleId { get; set; }
    public int TripId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int MaxPassengers { get; set; }

    /// <summary>Example models shown to the customer ("Swift, Dzire, Hyundai Exter").</summary>
    public string? Examples { get; set; }

    /// <summary>Whole-trip price when the group starts in Bhubaneswar.</summary>
    public decimal PriceFromBhubaneswar { get; set; }

    /// <summary>Whole-trip price when the group starts at the destination (local vehicle).</summary>
    public decimal PriceFromDestination { get; set; }

    public int SortOrder { get; set; }

    public Trip Trip { get; set; } = null!;
}

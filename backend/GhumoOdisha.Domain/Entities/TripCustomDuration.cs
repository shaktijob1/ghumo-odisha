namespace GhumoOdisha.Domain.Entities;

/// <summary>
/// A "Choose your own dates" length a trip offers (1 night / 2 days, 2 nights / 3 days…). The group
/// picks the start date; the end date is start + <see cref="Nights"/>. Priced per group size by its
/// <see cref="PriceBands"/>. A trip with no rows here doesn't offer custom dates at all.
/// </summary>
public class TripCustomDuration
{
    public int TripCustomDurationId { get; set; }
    public int TripId { get; set; }
    public int Nights { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Trip Trip { get; set; } = null!;
    public ICollection<TripCustomPriceBand> PriceBands { get; set; } = new List<TripCustomPriceBand>();
}

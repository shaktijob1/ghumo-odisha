namespace GhumoOdisha.Domain.Entities;

/// <summary>
/// One group-size band of a custom-dates duration: a group of <see cref="MinPersons"/>–<see cref="MaxPersons"/>
/// pays <see cref="TotalPrice"/> for the whole package, split equally (rounded up to the rupee).
/// Any number of bands per duration, so more can be added later (e.g. 13–20).
/// </summary>
public class TripCustomPriceBand
{
    public int TripCustomPriceBandId { get; set; }
    public int TripCustomDurationId { get; set; }
    public int MinPersons { get; set; }
    public int MaxPersons { get; set; }
    public decimal TotalPrice { get; set; }

    public TripCustomDuration Duration { get; set; } = null!;
}

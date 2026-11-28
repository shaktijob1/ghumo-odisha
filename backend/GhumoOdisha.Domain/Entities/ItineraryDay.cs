namespace GhumoOdisha.Domain.Entities;

public class ItineraryDay
{
    public int ItineraryDayId { get; set; }
    public int TripId { get; set; }
    /// <summary>
    /// Which itinerary this day belongs to: null = the trip's main itinerary (its fixed departures);
    /// 1, 2, 3… = the alternative "N Nights / N+1 Days" itinerary the admin added (customers switch
    /// between them on the trip page, e.g. for "Choose your own dates").
    /// </summary>
    public int? Nights { get; set; }
    public int DayNumber { get; set; }
    public string Title { get; set; } = null!;
    public string Description { get; set; } = null!;
    public int DisplayOrder { get; set; }

    public Trip Trip { get; set; } = null!;
    public ICollection<ItineraryPoint> ItineraryPoints { get; set; } = new List<ItineraryPoint>();
}

namespace GhumoOdisha.Application.Trips.Dtos;

/// <param name="Nights">Null = the main itinerary; 1, 2, 3… = the "N Nights / N+1 Days" itinerary this day belongs to.</param>
public record AddItineraryDayRequest(int DayNumber, string Title, string Description, int? Nights = null);

public record UpdateItineraryDayRequest(int DayNumber, string Title, string Description, int DisplayOrder);

public record AddItineraryPointRequest(string Time, string Description);

public record UpdateItineraryPointRequest(string Time, string Description, int DisplayOrder);

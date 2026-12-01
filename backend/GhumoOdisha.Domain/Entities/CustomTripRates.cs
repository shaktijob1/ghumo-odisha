namespace GhumoOdisha.Domain.Entities;

/// <summary>
/// "Customize your trip" rates shared by every trip (a single row): stay, food and the agency charge.
/// Each trip only sets its own vehicles (see TripCustomVehicle) and trip details (TripCustomBuilder).
/// No row yet = the built-in defaults (₹700 / person / night, ₹600 / person / day, ₹500 / person).
/// Stay and food are both charged per traveller — never per room.
/// </summary>
public class CustomTripRates
{
    public int CustomTripRatesId { get; set; }

    /// <summary>Ghumo Odisha's service charge, per traveller, on every customized booking.</summary>
    public decimal AgencyChargePerPerson { get; set; }

    /// <summary>Stay price per traveller per night.</summary>
    public decimal StayPricePerPersonPerNight { get; set; }

    /// <summary>Food price per traveller per day.</summary>
    public decimal FoodPricePerPersonPerDay { get; set; }

    public DateTime UpdatedAt { get; set; }
}

namespace GhumoOdisha.Application.CustomDates;

/// <summary>appsettings "CustomBooking" — rules for "Choose your own dates" bookings.</summary>
public class CustomBookingOptions
{
    public const string SectionName = "CustomBooking";

    /// <summary>The start date must be at least this many days after today (India date).</summary>
    public int MinLeadDays { get; set; } = 3;

    /// <summary>How far ahead a start date may be picked.</summary>
    public int MaxAdvanceDays { get; set; } = 365;
}

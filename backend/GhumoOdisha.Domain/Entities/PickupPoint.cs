namespace GhumoOdisha.Domain.Entities;

public class PickupPoint
{
    public int PickupPointId { get; set; }
    public int TripId { get; set; }
    public string Location { get; set; } = null!;
    public string Time { get; set; } = null!;
    public int DisplayOrder { get; set; }
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// Deleted by the admin while bookings still use it: hidden everywhere it's offered or listed, but
    /// kept so those bookings still show where the group was picked up. A point no booking used is
    /// removed outright instead.
    /// </summary>
    public bool IsArchived { get; set; }

    public Trip Trip { get; set; } = null!;
}

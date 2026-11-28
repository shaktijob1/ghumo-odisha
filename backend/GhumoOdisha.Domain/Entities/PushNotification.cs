namespace GhumoOdisha.Domain.Entities;

/// <summary>A browser notification an admin sent (Admin → Notifications), with how many browsers got it.</summary>
public class PushNotification
{
    public int PushNotificationId { get; set; }
    public string Title { get; set; } = null!;
    public string Body { get; set; } = null!;
    /// <summary>Page opened when the notification is tapped (site-relative, e.g. "/trips/2-daringbadi").</summary>
    public string? Url { get; set; }
    public int Recipients { get; set; }
    public int Delivered { get; set; }
    public int Failed { get; set; }
    public int SentByAdminUserId { get; set; }
    public DateTime SentAt { get; set; }
}

namespace GhumoOdisha.Domain.Entities;

/// <summary>
/// A browser that said yes to "Get alerts for new trips and price drops" (Web Push). The endpoint and
/// keys come from the browser; nothing about the person is stored unless they were signed in.
/// </summary>
public class PushSubscription
{
    public int PushSubscriptionId { get; set; }
    /// <summary>The browser vendor's push URL for this browser — unique.</summary>
    public string Endpoint { get; set; } = null!;
    public string P256dh { get; set; } = null!;
    public string Auth { get; set; } = null!;
    /// <summary>Set when a signed-in customer turned alerts on.</summary>
    public int? CustomerId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? LastSentAt { get; set; }
}

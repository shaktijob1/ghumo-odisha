using GhumoOdisha.Application.Common;
using GhumoOdisha.Application.Exceptions;
using GhumoOdisha.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GhumoOdisha.Application.Notifications;

/// <summary>appsettings "WebPush": the VAPID keys browsers use to check our notifications really come from us.</summary>
public class WebPushOptions
{
    public const string SectionName = "WebPush";

    /// <summary>"mailto:…" or the site URL — sent to the browser vendors as our contact.</summary>
    public string Subject { get; set; } = "mailto:booking@ghumoodisha.com";
    public string PublicKey { get; set; } = "";
    /// <summary>Secret: keep it in user-secrets / environment variables, never in a committed file.</summary>
    public string PrivateKey { get; set; } = "";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(PublicKey) && !string.IsNullOrWhiteSpace(PrivateKey);
}

public enum PushResult { Delivered, Gone, Failed }

/// <summary>Sends one Web Push message to one browser (Infrastructure: the WebPush library).</summary>
public interface IPushSender
{
    Task<PushResult> SendAsync(PushSubscription subscription, string payloadJson, CancellationToken cancellationToken);
}

public record PushSubscribeRequest(string Endpoint, string P256dh, string Auth);

public record PushUnsubscribeRequest(string Endpoint);

public record SendPushRequest(string Title, string Body, string? Url);

public record PushNotificationDto(int PushNotificationId, string Title, string Body, string? Url, int Recipients, int Delivered, int Failed, DateTime SentAt);

public record PushSummaryDto(bool Configured, int Subscribers, IReadOnlyList<PushNotificationDto> Recent);

public interface IPushNotificationService
{
    string? PublicKey { get; }
    Task SubscribeAsync(PushSubscribeRequest request, int? customerId, CancellationToken cancellationToken = default);
    Task UnsubscribeAsync(string endpoint, CancellationToken cancellationToken = default);
    Task<PushSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default);
    Task<PushNotificationDto> SendToAllAsync(SendPushRequest request, int adminUserId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Browser notifications ("Get alerts for new trips and price drops"). Visitors opt in from the site;
/// an admin sends a message to every subscribed browser from Admin → Notifications. Browsers that
/// unsubscribed or expired (the push service says 404 / 410) are removed as they're found.
/// </summary>
public class PushNotificationService(
    IGhumoOdishaDbContext db,
    IPushSender sender,
    IOptions<WebPushOptions> options,
    ILogger<PushNotificationService> logger) : IPushNotificationService
{
    private readonly WebPushOptions _options = options.Value;

    public string? PublicKey => _options.IsConfigured ? _options.PublicKey : null;

    public async Task SubscribeAsync(PushSubscribeRequest request, int? customerId, CancellationToken cancellationToken = default)
    {
        var endpoint = (request.Endpoint ?? "").Trim();
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || endpoint.Length > 700
            || string.IsNullOrWhiteSpace(request.P256dh) || request.P256dh.Length > 200
            || string.IsNullOrWhiteSpace(request.Auth) || request.Auth.Length > 100)
        {
            throw new ValidationAppException(["This browser's notification details aren't valid."]);
        }

        var existing = await db.PushSubscriptions.FirstOrDefaultAsync(s => s.Endpoint == endpoint, cancellationToken);
        if (existing is null)
        {
            db.PushSubscriptions.Add(new PushSubscription
            {
                Endpoint = endpoint,
                P256dh = request.P256dh.Trim(),
                Auth = request.Auth.Trim(),
                CustomerId = customerId,
                CreatedAt = DateTime.UtcNow,
            });
        }
        else
        {
            existing.P256dh = request.P256dh.Trim();
            existing.Auth = request.Auth.Trim();
            existing.CustomerId = customerId ?? existing.CustomerId;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UnsubscribeAsync(string endpoint, CancellationToken cancellationToken = default)
    {
        var existing = await db.PushSubscriptions.FirstOrDefaultAsync(s => s.Endpoint == endpoint, cancellationToken);
        if (existing is null) return;
        db.PushSubscriptions.Remove(existing);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<PushSummaryDto> GetSummaryAsync(CancellationToken cancellationToken = default)
    {
        var subscribers = await db.PushSubscriptions.CountAsync(cancellationToken);
        var recent = await db.PushNotifications.AsNoTracking()
            .OrderByDescending(n => n.SentAt)
            .Take(20)
            .Select(n => new PushNotificationDto(n.PushNotificationId, n.Title, n.Body, n.Url, n.Recipients, n.Delivered, n.Failed, n.SentAt))
            .ToListAsync(cancellationToken);
        return new PushSummaryDto(_options.IsConfigured, subscribers, recent);
    }

    public async Task<PushNotificationDto> SendToAllAsync(SendPushRequest request, int adminUserId, CancellationToken cancellationToken = default)
    {
        if (!_options.IsConfigured)
        {
            throw new ConflictException("Browser notifications aren't set up yet — add the WebPush keys to the server settings.");
        }

        var title = (request.Title ?? "").Trim();
        var body = (request.Body ?? "").Trim();
        var url = string.IsNullOrWhiteSpace(request.Url) ? null : request.Url.Trim();
        var errors = new List<string>();
        if (title.Length is < 1 or > 80) errors.Add("Enter a title of up to 80 characters.");
        if (body.Length is < 1 or > 250) errors.Add("Enter a message of up to 250 characters.");
        // Only pages of this site: a notification can't be used to send people elsewhere.
        if (url is not null && (!url.StartsWith('/') || url.StartsWith("//") || url.Length > 300)) errors.Add("The link must be a page of this site, e.g. /trips/2-daringbadi.");
        if (errors.Count > 0) throw new ValidationAppException(errors);

        var payload = System.Text.Json.JsonSerializer.Serialize(new { title, body, url = url ?? "/" });
        var subscriptions = await db.PushSubscriptions.ToListAsync(cancellationToken);
        int delivered = 0, failed = 0;
        var now = DateTime.UtcNow;
        foreach (var subscription in subscriptions)
        {
            var result = await sender.SendAsync(subscription, payload, cancellationToken);
            switch (result)
            {
                case PushResult.Delivered:
                    delivered++;
                    subscription.LastSentAt = now;
                    break;
                case PushResult.Gone:
                    // The browser turned notifications off or the subscription expired — stop sending to it.
                    db.PushSubscriptions.Remove(subscription);
                    failed++;
                    break;
                default:
                    failed++;
                    break;
            }
        }

        var record = new PushNotification
        {
            Title = title,
            Body = body,
            Url = url,
            Recipients = subscriptions.Count,
            Delivered = delivered,
            Failed = failed,
            SentByAdminUserId = adminUserId,
            SentAt = now,
        };
        db.PushNotifications.Add(record);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Push notification {Title} sent to {Delivered} of {Recipients} browsers.", title, delivered, subscriptions.Count);
        return new PushNotificationDto(record.PushNotificationId, title, body, url, record.Recipients, delivered, failed, now);
    }
}

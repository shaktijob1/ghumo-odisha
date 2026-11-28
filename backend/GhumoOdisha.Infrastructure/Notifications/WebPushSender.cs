using System.Net;
using GhumoOdisha.Application.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WebPush;
using DomainPushSubscription = GhumoOdisha.Domain.Entities.PushSubscription;

namespace GhumoOdisha.Infrastructure.Notifications;

/// <summary>Web Push through the browser vendors' push services, signed with our VAPID keys.</summary>
public class WebPushSender(IOptions<WebPushOptions> options, ILogger<WebPushSender> logger) : IPushSender, IDisposable
{
    private readonly WebPushClient _client = new();
    private readonly VapidDetails _vapid = new(options.Value.Subject, options.Value.PublicKey, options.Value.PrivateKey);

    public async Task<PushResult> SendAsync(DomainPushSubscription subscription, string payloadJson, CancellationToken cancellationToken)
    {
        try
        {
            await _client.SendNotificationAsync(
                new WebPush.PushSubscription(subscription.Endpoint, subscription.P256dh, subscription.Auth),
                payloadJson, _vapid, cancellationToken);
            return PushResult.Delivered;
        }
        catch (WebPushException ex) when (ex.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)
        {
            return PushResult.Gone;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Push notification to subscription {PushSubscriptionId} failed.", subscription.PushSubscriptionId);
            return PushResult.Failed;
        }
    }

    public void Dispose() => _client.Dispose();
}

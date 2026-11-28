using System.IdentityModel.Tokens.Jwt;
using GhumoOdisha.Api.Auth;
using GhumoOdisha.Application.Auth;
using GhumoOdisha.Application.Common;
using GhumoOdisha.Application.Notifications;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GhumoOdisha.Api.Controllers;

/// <summary>Visitors turning browser notifications on / off ("Get alerts for new trips and price drops").</summary>
[ApiController]
[Route("api/push")]
public class PushController(IPushNotificationService push) : ControllerBase
{
    /// <summary>The VAPID public key the browser subscribes with (null = notifications not set up).</summary>
    [HttpGet("public-key")]
    public ActionResult<ApiResponse<object>> GetPublicKey() =>
        Ok(ApiResponse<object>.Ok(new { publicKey = push.PublicKey }));

    [HttpPost("subscribe")]
    [EnableRateLimiting("AuthIp")]
    public async Task<ActionResult<ApiResponse<object>>> Subscribe(PushSubscribeRequest request, CancellationToken cancellationToken)
    {
        // Linked to the customer only when a signed-in customer turns alerts on.
        int? customerId = User.IsInRole("Customer") && int.TryParse(User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var id) ? id : null;
        await push.SubscribeAsync(request, customerId, cancellationToken);
        return Ok(ApiResponse<object>.Ok(new { }, "Notifications on."));
    }

    [HttpPost("unsubscribe")]
    [EnableRateLimiting("AuthIp")]
    public async Task<ActionResult<ApiResponse<object>>> Unsubscribe(PushUnsubscribeRequest request, CancellationToken cancellationToken)
    {
        await push.UnsubscribeAsync(request.Endpoint ?? "", cancellationToken);
        return Ok(ApiResponse<object>.Ok(new { }, "Notifications off."));
    }
}

/// <summary>Admin → Notifications: send a browser notification to everyone who turned them on.</summary>
[ApiController]
[Route("api/admin/notifications")]
[Authorize(Roles = AdminRoles.Admin)]
public class AdminNotificationsController(IPushNotificationService push) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<PushSummaryDto>>> GetSummary(CancellationToken cancellationToken) =>
        Ok(ApiResponse<PushSummaryDto>.Ok(await push.GetSummaryAsync(cancellationToken)));

    [HttpPost]
    public async Task<ActionResult<ApiResponse<PushNotificationDto>>> Send(SendPushRequest request, CancellationToken cancellationToken)
    {
        var result = await push.SendToAllAsync(request, User.GetAdminId(), cancellationToken);
        return Ok(ApiResponse<PushNotificationDto>.Ok(result, $"Sent to {result.Delivered} of {result.Recipients} browser(s)."));
    }
}

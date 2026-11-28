using GhumoOdisha.Application.Bookings;
using GhumoOdisha.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace GhumoOdisha.Api.Controllers;

/// <summary>Home page "live" booking numbers and the latest bookings (first name + initial only).</summary>
[ApiController]
[Route("api/social-proof")]
public class SocialProofController(ISocialProofService socialProof) : ControllerBase
{
    [HttpGet]
    [ResponseCache(Duration = 30, Location = ResponseCacheLocation.Any)]
    public async Task<ActionResult<ApiResponse<SocialProofDto>>> Get(CancellationToken cancellationToken) =>
        Ok(ApiResponse<SocialProofDto>.Ok(await socialProof.GetAsync(cancellationToken)));
}

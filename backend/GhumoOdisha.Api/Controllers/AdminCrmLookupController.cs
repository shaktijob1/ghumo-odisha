using GhumoOdisha.Application.Auth;
using GhumoOdisha.Application.Common;
using GhumoOdisha.Application.Crm;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GhumoOdisha.Api.Controllers;

/// <summary>Trip and departure pickers for the CRM pages (admins and CRM agents).</summary>
[ApiController]
[Route("api/admin/crm/lookup")]
[Authorize(Roles = AdminRoles.AdminOrCrmAgent)]
public class AdminCrmLookupController(ICrmLookupService lookup) : ControllerBase
{
    [HttpGet("trips")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<CrmTripOptionDto>>>> GetTrips([FromQuery] bool activeOnly = false, CancellationToken cancellationToken = default) =>
        Ok(ApiResponse<IReadOnlyList<CrmTripOptionDto>>.Ok(await lookup.GetTripsAsync(activeOnly, cancellationToken)));

    [HttpGet("departures")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<CrmDepartureOptionDto>>>> GetDepartures([FromQuery] int tripId, [FromQuery] bool includePast = false, CancellationToken cancellationToken = default) =>
        Ok(ApiResponse<IReadOnlyList<CrmDepartureOptionDto>>.Ok(await lookup.GetDeparturesAsync(tripId, includePast, cancellationToken)));
}

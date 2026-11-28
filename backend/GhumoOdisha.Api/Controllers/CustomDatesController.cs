using GhumoOdisha.Api.Auth;
using GhumoOdisha.Application.Bookings;
using GhumoOdisha.Application.Bookings.Dtos;
using GhumoOdisha.Application.Common;
using GhumoOdisha.Application.CustomDates;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GhumoOdisha.Api.Controllers;

/// <summary>"Choose your own dates": the trip page's options, and the customer's booking request.</summary>
[ApiController]
public class CustomDatesController(ICustomDateService customDates, IBookingService bookingService) : ControllerBase
{
    [HttpGet("api/trips/{tripId:int}/custom-dates")]
    public async Task<ActionResult<ApiResponse<CustomDateOptionsDto>>> GetOptions(int tripId, CancellationToken cancellationToken)
    {
        var result = await customDates.GetOptionsAsync(tripId, cancellationToken);
        return Ok(ApiResponse<CustomDateOptionsDto>.Ok(result));
    }

    /// <summary>Only the choices come from the browser (trip, length, start date, gents, ladies) — the price is looked up here.</summary>
    [HttpPost("api/bookings/custom")]
    [Authorize(Roles = "Customer")]
    public async Task<ActionResult<ApiResponse<CreateBookingResult>>> RequestCustomBooking(CreateCustomBookingRequest request, CancellationToken cancellationToken)
    {
        var result = await bookingService.RequestCustomBookingAsync(User.GetCustomerId(), request, cancellationToken);
        return Ok(ApiResponse<CreateBookingResult>.Ok(result, "Booking request submitted."));
    }
}

/// <summary>Admin → Trip → Custom dates pricing (lengths offered and group-size package prices).</summary>
[ApiController]
[Route("api/admin/trips/{tripId:int}/custom-pricing")]
[Authorize(Roles = "Admin")]
public class AdminCustomDatesController(ICustomDateService customDates) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<AdminCustomPricingDto>>> Get(int tripId, CancellationToken cancellationToken)
    {
        var result = await customDates.GetAdminPricingAsync(tripId, cancellationToken);
        return Ok(ApiResponse<AdminCustomPricingDto>.Ok(result));
    }

    [HttpPut]
    public async Task<ActionResult<ApiResponse<AdminCustomPricingDto>>> Save(int tripId, SaveCustomPricingRequest request, CancellationToken cancellationToken)
    {
        var result = await customDates.SavePricingAsync(tripId, request, cancellationToken);
        return Ok(ApiResponse<AdminCustomPricingDto>.Ok(result, "Custom dates pricing saved."));
    }
}

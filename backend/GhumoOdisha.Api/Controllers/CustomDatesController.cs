using GhumoOdisha.Api.Auth;
using GhumoOdisha.Application.Bookings;
using GhumoOdisha.Application.Bookings.Dtos;
using GhumoOdisha.Application.Common;
using GhumoOdisha.Application.CustomDates;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GhumoOdisha.Api.Controllers;

/// <summary>"Choose your own dates": the trip page's options, and the customer's booking request.</summary>
[ApiController]
public class CustomDatesController(ICustomDateService customDates, ICustomTripBuilderService tripBuilder, IBookingService bookingService) : ControllerBase
{
    [HttpGet("api/trips/{tripId:int}/custom-dates")]
    public async Task<ActionResult<ApiResponse<CustomDateOptionsDto>>> GetOptions(int tripId, CancellationToken cancellationToken)
    {
        var result = await customDates.GetOptionsAsync(tripId, cancellationToken);
        return Ok(ApiResponse<CustomDateOptionsDto>.Ok(result));
    }

    /// <summary>"Customize your trip" live price: choices in, total out — the breakdown never leaves the server.</summary>
    [HttpPost("api/trips/{tripId:int}/custom-quote")]
    [EnableRateLimiting("CustomQuote")]
    public async Task<ActionResult<ApiResponse<CustomTripQuoteDto>>> Quote(int tripId, CustomTripQuoteRequest request, CancellationToken cancellationToken)
    {
        var result = await tripBuilder.QuoteAsync(tripId, request, cancellationToken);
        return Ok(ApiResponse<CustomTripQuoteDto>.Ok(result));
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

/// <summary>Admin → "Customize your trip" stay, food and agency rates — the same for every trip.</summary>
[ApiController]
[Route("api/admin/custom-trip-rates")]
[Authorize(Roles = "Admin")]
public class AdminCustomTripRatesController(ICustomTripBuilderService tripBuilder) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<CustomTripRatesDto>>> Get(CancellationToken cancellationToken)
    {
        var result = await tripBuilder.GetRatesAsync(cancellationToken);
        return Ok(ApiResponse<CustomTripRatesDto>.Ok(result));
    }

    [HttpPut]
    public async Task<ActionResult<ApiResponse<CustomTripRatesDto>>> Save(CustomTripRatesDto request, CancellationToken cancellationToken)
    {
        var result = await tripBuilder.SaveRatesAsync(request, cancellationToken);
        return Ok(ApiResponse<CustomTripRatesDto>.Ok(result, "Stay and food prices saved for every trip."));
    }
}

/// <summary>Admin → Trip → Customize your trip (this trip's vehicles, train fare and lengths).</summary>
[ApiController]
[Route("api/admin/trips/{tripId:int}/custom-builder")]
[Authorize(Roles = "Admin")]
public class AdminCustomTripBuilderController(ICustomTripBuilderService tripBuilder) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<AdminCustomBuilderDto>>> Get(int tripId, CancellationToken cancellationToken)
    {
        var result = await tripBuilder.GetAdminAsync(tripId, cancellationToken);
        return Ok(ApiResponse<AdminCustomBuilderDto>.Ok(result));
    }

    [HttpPut]
    public async Task<ActionResult<ApiResponse<AdminCustomBuilderDto>>> Save(int tripId, SaveCustomBuilderRequest request, CancellationToken cancellationToken)
    {
        var result = await tripBuilder.SaveAsync(tripId, request, cancellationToken);
        return Ok(ApiResponse<AdminCustomBuilderDto>.Ok(result, result.IsEnabled ? "Customize your trip saved and switched on." : "Customize your trip saved (switched off)."));
    }
}

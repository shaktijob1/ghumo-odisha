using GhumoOdisha.Api.Auth;
using GhumoOdisha.Application.Auth;
using GhumoOdisha.Application.Bookings;
using GhumoOdisha.Application.Bookings.Dtos;
using GhumoOdisha.Application.Common;
using GhumoOdisha.Application.Crm;
using GhumoOdisha.Application.Crm.Dtos;
using GhumoOdisha.Application.Exceptions;
using GhumoOdisha.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GhumoOdisha.Api.Controllers;

/// <summary>
/// Admin → CRM → "Create booking": the phone / walk-in booking made from the CRM. It goes through the
/// same CreateManualBookingAsync (and so the same confirm and seat-deduction path) as Admin → Bookings
/// → Add booking. A CRM agent books for a customer assigned to them, or a new customer — who is added
/// to the CRM first (same duplicate-number check) and assigned to the agent.
/// </summary>
[ApiController]
[Route("api/admin/crm/bookings")]
[Authorize(Roles = AdminRoles.AdminOrCrmAgent)]
public class AdminCrmBookingsController(IBookingService bookingService, ICrmCustomerService crmCustomers, IGhumoOdishaDbContext db) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<ApiResponse<object>>> Create(CreateManualBookingRequest request, CancellationToken cancellationToken)
    {
        var scope = User.CrmScope();
        if (request.CustomerId is { } customerId)
        {
            await CrmAccess.EnsureCustomerAsync(db, scope, customerId, cancellationToken);
        }
        else
        {
            // New customer: into the CRM first (assigned to the agent, or to the admin making it).
            if (string.IsNullOrWhiteSpace(request.NewCustomerName) || string.IsNullOrWhiteSpace(request.NewCustomerPhoneNumber))
            {
                throw new ValidationAppException(["Enter the new customer's name and mobile number."]);
            }

            var newCustomerId = await AddCustomerAsync(request, scope ?? User.GetAdminId(), cancellationToken);
            request = request with { CustomerId = newCustomerId, NewCustomerName = null, NewCustomerPhoneNumber = null, NewCustomerEmail = null };
        }

        var bookingId = await bookingService.CreateManualBookingAsync(request, cancellationToken);
        return Ok(ApiResponse<object>.Ok(new { bookingId, customerId = request.CustomerId }, "Booking confirmed and payment recorded."));
    }

    private async Task<int> AddCustomerAsync(CreateManualBookingRequest request, int assignTo, CancellationToken cancellationToken)
    {
        var source = request.BookingSource switch
        {
            BookingSource.Phone => LeadSource.Phone,
            BookingSource.WhatsApp => LeadSource.WhatsApp,
            BookingSource.Offline => LeadSource.WalkIn,
            _ => LeadSource.Website
        };

        try
        {
            return await crmCustomers.CreateCustomerAsync(new CreateCrmCustomerRequest(
                request.NewCustomerName!.Trim(), request.NewCustomerPhoneNumber!.Trim(), null,
                string.IsNullOrWhiteSpace(request.NewCustomerEmail) ? null : request.NewCustomerEmail.Trim(),
                WhatsAppAvailable: true, City: null, source, CrmStatus.NewLead, Summary: null,
                AssignedAdminUserId: assignTo, Interest: null, NextFollowUpDate: null, FollowUpNote: null),
                User.GetAdminId(), cancellationToken);
        }
        catch (ConflictException) when (User.CrmScope() is not null)
        {
            // Agents learn only that the number is taken — not whose customer it is.
            throw new ConflictException("A customer with this mobile number already exists in the CRM. Search for them, or ask an admin to assign them to you.");
        }
    }
}

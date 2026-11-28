using GhumoOdisha.Api.Auth;
using GhumoOdisha.Application.Auth;
using GhumoOdisha.Application.Common;
using GhumoOdisha.Application.Crm;
using GhumoOdisha.Application.Crm.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GhumoOdisha.Api.Controllers;

/// <summary>
/// Admin → CRM → Customers. The same customers as the website, with CRM fields. CRM agents see and
/// change only the customers assigned to them, and everything they add is assigned to them.
/// </summary>
[ApiController]
[Route("api/admin/crm")]
[Authorize(Roles = AdminRoles.AdminOrCrmAgent)]
public class AdminCrmCustomersController(ICrmCustomerService customers, IGhumoOdishaDbContext db) : ControllerBase
{
    [HttpGet("customers")]
    public async Task<ActionResult<ApiResponse<PagedResult<CrmCustomerListItemDto>>>> GetCustomers([FromQuery] CrmCustomerFilter filter, CancellationToken cancellationToken)
    {
        if (User.CrmScope() is { } scope) filter = filter with { AssignedAdminUserId = scope };
        return Ok(ApiResponse<PagedResult<CrmCustomerListItemDto>>.Ok(await customers.GetCustomersAsync(filter, cancellationToken)));
    }

    [HttpGet("customers/{id:int}")]
    public async Task<ActionResult<ApiResponse<CrmCustomerDetailDto>>> GetCustomer(int id, CancellationToken cancellationToken)
    {
        await CrmAccess.EnsureCustomerAsync(db, User.CrmScope(), id, cancellationToken);
        return Ok(ApiResponse<CrmCustomerDetailDto>.Ok(await customers.GetCustomerAsync(id, cancellationToken)));
    }

    /// <summary>Duplicate check before adding a customer: is this mobile already someone's (main or alternate)?</summary>
    [HttpGet("customers/check-phone")]
    public async Task<ActionResult<ApiResponse<CrmDuplicateCheckDto>>> CheckPhone([FromQuery] string phone, [FromQuery] int? exceptCustomerId, CancellationToken cancellationToken)
    {
        var result = await customers.CheckPhoneAsync(phone, exceptCustomerId, cancellationToken);
        // An agent learns only that the number is taken — not whose customer it is, unless it's theirs.
        if (result.Exists && result.CustomerId is { } found && User.CrmScope() is { } scope
            && !await IsAssignedAsync(found, scope, cancellationToken))
        {
            result = new CrmDuplicateCheckDto(true, null, null, null, null, 0, 0, result.MatchedAlternate);
        }

        return Ok(ApiResponse<CrmDuplicateCheckDto>.Ok(result));
    }

    [HttpPost("customers")]
    public async Task<ActionResult<ApiResponse<object>>> CreateCustomer(CreateCrmCustomerRequest request, CancellationToken cancellationToken)
    {
        if (User.CrmScope() is { } scope) request = request with { AssignedAdminUserId = scope };
        var customerId = await HideOtherCustomersAsync(() => customers.CreateCustomerAsync(request, User.GetAdminId(), cancellationToken));
        return Ok(ApiResponse<object>.Ok(new { customerId }, "Customer added."));
    }

    [HttpPut("customers/{id:int}")]
    public async Task<ActionResult<ApiResponse<object>>> UpdateCustomer(int id, UpdateCrmCustomerRequest request, CancellationToken cancellationToken)
    {
        if (User.CrmScope() is { } scope)
        {
            await CrmAccess.EnsureCustomerAsync(db, scope, id, cancellationToken);
            // Agents can't hand their customers to someone else (only an admin reassigns).
            request = request with { AssignedAdminUserId = scope };
        }

        await HideOtherCustomersAsync(async () => { await customers.UpdateCustomerAsync(id, request, User.GetAdminId(), cancellationToken); return 0; });
        return Ok(ApiResponse<object>.Ok(new { }, "Customer updated."));
    }

    [HttpPut("customers/{id:int}/status")]
    public async Task<ActionResult<ApiResponse<object>>> ChangeStatus(int id, ChangeCrmStatusRequest request, CancellationToken cancellationToken)
    {
        await CrmAccess.EnsureCustomerAsync(db, User.CrmScope(), id, cancellationToken);
        await customers.ChangeStatusAsync(id, request, User.GetAdminId(), cancellationToken);
        return Ok(ApiResponse<object>.Ok(new { }, "Status updated."));
    }

    [HttpPost("customers/{id:int}/notes")]
    public async Task<ActionResult<ApiResponse<CrmNoteDto>>> AddNote(int id, AddCrmNoteRequest request, CancellationToken cancellationToken)
    {
        await CrmAccess.EnsureCustomerAsync(db, User.CrmScope(), id, cancellationToken);
        return Ok(ApiResponse<CrmNoteDto>.Ok(await customers.AddNoteAsync(id, request, User.GetAdminId(), cancellationToken), "Note added."));
    }

    /// <summary>People a customer or follow-up can be assigned to (an agent only ever gets themselves).</summary>
    [HttpGet("admins")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<CrmAdminUserDto>>>> GetAdmins(CancellationToken cancellationToken)
    {
        var all = await customers.GetAdminUsersAsync(cancellationToken);
        var visible = User.CrmScope() is { } scope ? all.Where(a => a.AdminUserId == scope).ToList() : all;
        return Ok(ApiResponse<IReadOnlyList<CrmAdminUserDto>>.Ok(visible));
    }

    /// <summary>A duplicate-number error names the existing customer — an agent only learns that the number is taken.</summary>
    private async Task<T> HideOtherCustomersAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (Application.Exceptions.ConflictException) when (User.CrmScope() is not null)
        {
            throw new Application.Exceptions.ConflictException("A customer with this mobile number already exists in the CRM. Ask an admin to assign them to you.");
        }
    }

    private Task<bool> IsAssignedAsync(int customerId, int scope, CancellationToken cancellationToken) =>
        Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.AnyAsync(
            db.Customers, c => c.CustomerId == customerId && c.AssignedAdminUserId == scope, cancellationToken);
}

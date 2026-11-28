using GhumoOdisha.Application.Common;
using GhumoOdisha.Application.Exceptions;
using Microsoft.EntityFrameworkCore;

namespace GhumoOdisha.Application.Crm;

/// <summary>
/// CRM agents only see and act on the customers assigned to them. <c>scope</c> is null for an admin
/// (no restriction) or the agent's own AdminUserId. Anything outside it reads as "not found", so an
/// agent can't even learn that another customer exists.
/// </summary>
public static class CrmAccess
{
    public static async Task EnsureCustomerAsync(IGhumoOdishaDbContext db, int? scope, int customerId, CancellationToken cancellationToken)
    {
        if (scope is null) return;
        if (!await db.Customers.AnyAsync(c => c.CustomerId == customerId && c.AssignedAdminUserId == scope, cancellationToken))
        {
            throw new NotFoundException("Customer not found.");
        }
    }

    public static async Task EnsureInterestAsync(IGhumoOdishaDbContext db, int? scope, int customerTripInterestId, CancellationToken cancellationToken)
    {
        if (scope is null) return;
        if (!await db.CustomerTripInterests.AnyAsync(i => i.CustomerTripInterestId == customerTripInterestId && i.Customer.AssignedAdminUserId == scope, cancellationToken))
        {
            throw new NotFoundException("Trip interest not found.");
        }
    }

    public static async Task EnsureFollowUpAsync(IGhumoOdishaDbContext db, int? scope, int crmFollowUpId, CancellationToken cancellationToken)
    {
        if (scope is null) return;
        if (!await db.CrmFollowUps.AnyAsync(f => f.CrmFollowUpId == crmFollowUpId && f.Customer.AssignedAdminUserId == scope, cancellationToken))
        {
            throw new NotFoundException("Follow-up not found.");
        }
    }

    public static async Task EnsureMessageAsync(IGhumoOdishaDbContext db, int? scope, int crmCommunicationId, CancellationToken cancellationToken)
    {
        if (scope is null) return;
        if (!await db.CrmCommunications.AnyAsync(m => m.CrmCommunicationId == crmCommunicationId && m.Customer.AssignedAdminUserId == scope, cancellationToken))
        {
            throw new NotFoundException("Message not found.");
        }
    }
}

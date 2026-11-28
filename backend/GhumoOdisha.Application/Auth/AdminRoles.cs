namespace GhumoOdisha.Application.Auth;

/// <summary>Roles of the people who sign in at /admin.</summary>
public static class AdminRoles
{
    /// <summary>The organizer: every admin screen.</summary>
    public const string Admin = "Admin";

    /// <summary>
    /// Sales / CRM staff: only Admin → CRM, only the customers assigned to them, and bookings made from
    /// a customer's CRM page. Every other admin endpoint is "Admin" only, so it's refused for them.
    /// </summary>
    public const string CrmAgent = "CrmAgent";

    /// <summary>For [Authorize(Roles = …)] on the CRM endpoints agents may use.</summary>
    public const string AdminOrCrmAgent = Admin + "," + CrmAgent;

    public static bool IsValid(string role) => role is Admin or CrmAgent;
}

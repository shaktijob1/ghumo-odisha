namespace GhumoOdisha.Domain.Entities;

public class AdminUser
{
    public int AdminUserId { get; set; }
    public string Username { get; set; } = null!;
    public string Email { get; set; } = null!;
    public string PasswordHash { get; set; } = null!;
    /// <summary>"Admin" (everything) or "CrmAgent" (only the CRM, only their assigned customers) — see AdminRoles.</summary>
    public string Role { get; set; } = null!;
    /// <summary>Switched off by an admin: can't sign in, and tokens already issued stop working.</summary>
    public bool IsDisabled { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? LastLoginAt { get; set; }
}

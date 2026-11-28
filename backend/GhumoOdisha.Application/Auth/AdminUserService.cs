using GhumoOdisha.Application.Common;
using GhumoOdisha.Application.Exceptions;
using GhumoOdisha.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace GhumoOdisha.Application.Auth;

/// <summary>Admin → Team: one row per person who can sign in at /admin. The password hash is never returned.</summary>
public record AdminUserDto(int AdminUserId, string Username, string Email, string Role, bool IsDisabled, DateTime CreatedAt, DateTime? LastLoginAt, int AssignedCustomers);

public record CreateAdminUserRequest(string Username, string Email, string Password, string Role);

public record UpdateAdminUserRequest(string Email, string Role, bool IsDisabled);

public record ResetAdminPasswordRequest(string Password);

public interface IAdminUserService
{
    Task<IReadOnlyList<AdminUserDto>> GetUsersAsync(CancellationToken cancellationToken = default);
    Task<int> CreateUserAsync(CreateAdminUserRequest request, CancellationToken cancellationToken = default);
    Task UpdateUserAsync(int adminUserId, UpdateAdminUserRequest request, int currentAdminUserId, CancellationToken cancellationToken = default);
    Task ResetPasswordAsync(int adminUserId, ResetAdminPasswordRequest request, CancellationToken cancellationToken = default);
}

public class AdminUserService(IGhumoOdishaDbContext db, IPinHasher passwordHasher) : IAdminUserService
{
    private const int MinPasswordLength = 8;

    public async Task<IReadOnlyList<AdminUserDto>> GetUsersAsync(CancellationToken cancellationToken = default) =>
        await db.AdminUsers.AsNoTracking()
            .OrderBy(a => a.Role).ThenBy(a => a.Username)
            .Select(a => new AdminUserDto(a.AdminUserId, a.Username, a.Email, a.Role, a.IsDisabled, a.CreatedAt, a.LastLoginAt,
                db.Customers.Count(c => c.AssignedAdminUserId == a.AdminUserId)))
            .ToListAsync(cancellationToken);

    public async Task<int> CreateUserAsync(CreateAdminUserRequest request, CancellationToken cancellationToken = default)
    {
        var username = (request.Username ?? "").Trim();
        var email = (request.Email ?? "").Trim();
        var errors = new List<string>();
        if (username.Length is < 3 or > 100) errors.Add("Username must be 3–100 characters.");
        if (!email.Contains('@') || email.Length > 200) errors.Add("Enter a valid email address.");
        if (!AdminRoles.IsValid(request.Role)) errors.Add("Choose a role: Admin or CRM agent.");
        errors.AddRange(PasswordErrors(request.Password));
        if (errors.Count > 0) throw new ValidationAppException(errors);

        if (await db.AdminUsers.AnyAsync(a => a.Username == username, cancellationToken))
        {
            throw new ConflictException("That username is already taken.");
        }

        var user = new AdminUser
        {
            Username = username,
            Email = email,
            PasswordHash = passwordHasher.Hash(request.Password),
            Role = request.Role,
            CreatedAt = DateTime.UtcNow,
        };
        db.AdminUsers.Add(user);
        await db.SaveChangesAsync(cancellationToken);
        return user.AdminUserId;
    }

    public async Task UpdateUserAsync(int adminUserId, UpdateAdminUserRequest request, int currentAdminUserId, CancellationToken cancellationToken = default)
    {
        var user = await db.AdminUsers.FirstOrDefaultAsync(a => a.AdminUserId == adminUserId, cancellationToken)
            ?? throw new NotFoundException("User not found.");

        var email = (request.Email ?? "").Trim();
        if (!email.Contains('@') || email.Length > 200) throw new ValidationAppException(["Enter a valid email address."]);
        if (!AdminRoles.IsValid(request.Role)) throw new ValidationAppException(["Choose a role: Admin or CRM agent."]);

        // Never lock yourself out, and always keep at least one working admin.
        if (adminUserId == currentAdminUserId && (request.IsDisabled || request.Role != AdminRoles.Admin))
        {
            throw new ConflictException("You can't disable your own account or remove your own admin role.");
        }

        var losesAdmin = user.Role == AdminRoles.Admin && !user.IsDisabled && (request.IsDisabled || request.Role != AdminRoles.Admin);
        if (losesAdmin && !await db.AdminUsers.AnyAsync(a => a.AdminUserId != adminUserId && a.Role == AdminRoles.Admin && !a.IsDisabled, cancellationToken))
        {
            throw new ConflictException("At least one active admin must remain.");
        }

        user.Email = email;
        user.Role = request.Role;
        user.IsDisabled = request.IsDisabled;
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task ResetPasswordAsync(int adminUserId, ResetAdminPasswordRequest request, CancellationToken cancellationToken = default)
    {
        var errors = PasswordErrors(request.Password);
        if (errors.Count > 0) throw new ValidationAppException(errors);

        var user = await db.AdminUsers.FirstOrDefaultAsync(a => a.AdminUserId == adminUserId, cancellationToken)
            ?? throw new NotFoundException("User not found.");
        user.PasswordHash = passwordHasher.Hash(request.Password);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static List<string> PasswordErrors(string? password) =>
        string.IsNullOrEmpty(password) || password.Length < MinPasswordLength || password.Length > 128
            ? [$"Password must be at least {MinPasswordLength} characters."]
            : [];
}

using GhumoOdisha.Api.Auth;
using GhumoOdisha.Application.Auth;
using GhumoOdisha.Application.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GhumoOdisha.Api.Controllers;

/// <summary>Admin → Team: add admins and CRM agents, change roles, reset passwords, disable accounts.</summary>
[ApiController]
[Route("api/admin/users")]
[Authorize(Roles = AdminRoles.Admin)]
public class AdminUsersController(IAdminUserService users) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminUserDto>>>> GetUsers(CancellationToken cancellationToken) =>
        Ok(ApiResponse<IReadOnlyList<AdminUserDto>>.Ok(await users.GetUsersAsync(cancellationToken)));

    [HttpPost]
    public async Task<ActionResult<ApiResponse<object>>> Create(CreateAdminUserRequest request, CancellationToken cancellationToken)
    {
        var adminUserId = await users.CreateUserAsync(request, cancellationToken);
        return Ok(ApiResponse<object>.Ok(new { adminUserId }, "User added."));
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<ApiResponse<object>>> Update(int id, UpdateAdminUserRequest request, CancellationToken cancellationToken)
    {
        await users.UpdateUserAsync(id, request, User.GetAdminId(), cancellationToken);
        return Ok(ApiResponse<object>.Ok(new { }, "User updated."));
    }

    [HttpPut("{id:int}/password")]
    public async Task<ActionResult<ApiResponse<object>>> ResetPassword(int id, ResetAdminPasswordRequest request, CancellationToken cancellationToken)
    {
        await users.ResetPasswordAsync(id, request, cancellationToken);
        return Ok(ApiResponse<object>.Ok(new { }, "Password changed."));
    }
}

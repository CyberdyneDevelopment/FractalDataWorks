namespace Fdw.Services.Users.Clients;

using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Users.Clients.Models;
using Fdw.Web.Clients.Abstractions;
using Microsoft.Extensions.Logging;

/// <summary>
/// API client for user management.
/// </summary>
public class UserApiClient : ApiClientBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="UserApiClient"/> class.
    /// </summary>
    public UserApiClient(HttpClient httpClient, ILogger<UserApiClient> logger)
        : base(httpClient, logger)
    {
    }

    /// <summary>
    /// Gets a list of all users.
    /// </summary>
    /// <returns>A result containing the list of user summaries.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<IReadOnlyList<UserSummaryPayload>>> GetUsers(CancellationToken ct = default)
        => GetList<UserSummaryPayload>("users", ct);

    /// <summary>
    /// Gets a specific user by their unique identifier: <c>POST users/get</c>.
    /// </summary>
    /// <returns>A result containing the user detail.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<UserDetailPayload>> GetUser(Guid id, CancellationToken ct = default)
        => Post<GetUserPayload, UserDetailPayload>("users/get", new GetUserPayload { IdOrName = id.ToString() }, ct);

    /// <summary>
    /// Gets the detailed information for the currently authenticated user.
    /// </summary>
    /// <returns>A result containing the current user detail.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<UserDetailPayload>> GetCurrentUser(CancellationToken ct = default)
        => Get<UserDetailPayload>("users/me", ct);

    /// <summary>
    /// Creates a new user. Returns the created user as the canonical resource DTO (API-65).
    /// </summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<UserDetailPayload>> CreateUser(CreateUserRequest request, CancellationToken ct = default)
        => Post<CreateUserRequest, UserDetailPayload>("users", request, ct);

    /// <summary>
    /// Updates an existing user.
    /// </summary>
    /// <returns>A result containing the updated user detail.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<UserDetailPayload>> UpdateUser(string name, UpdateUserPayload request, CancellationToken ct = default)
        => Patch<UpdateUserPayload, UserDetailPayload>($"users/{name}", request, ct);

    /// <summary>
    /// Deletes a specific user.
    /// </summary>
    /// <returns>A result indicating whether the deletion succeeded.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result> DeleteUser(Guid id, CancellationToken ct = default)
        => Delete($"users/{id}", ct);

    /// <summary>
    /// Gets the roles assigned to a specific user.
    /// </summary>
    /// <returns>A result containing the user's roles.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result<UserRolesResponse>> GetUserRoles(Guid id, CancellationToken ct = default)
        => Get<UserRolesResponse>($"users/{id}/roles", ct);

    /// <summary>
    /// Assigns a role to a specific user.
    /// </summary>
    /// <returns>A result indicating whether the role assignment succeeded.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result> AssignUserRole(Guid id, AssignRoleRequest request, CancellationToken ct = default)
        => Post($"users/{id}/roles", request, ct);

    /// <summary>
    /// Revokes a role from a specific user.
    /// </summary>
    /// <returns>A result indicating whether the role revocation succeeded.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result> RevokeUserRole(Guid id, string roleName, CancellationToken ct = default)
        => Delete($"users/{id}/roles/{roleName}", ct);

    /// <summary>
    /// Resets a user's password without requiring their current one (admin operation).
    /// </summary>
    /// <returns>A result indicating whether the reset succeeded.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public virtual Task<Result> ResetPassword(Guid id, string newPassword, CancellationToken ct = default)
        => Post($"users/{id}/reset-password", new ResetPasswordPayload { NewPassword = newPassword }, ct);
}

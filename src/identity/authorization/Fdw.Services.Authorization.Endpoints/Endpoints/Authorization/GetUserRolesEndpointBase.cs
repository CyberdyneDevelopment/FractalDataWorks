using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Users;
using Fdw.Services.Users.Configuration;
using Microsoft.Extensions.Logging;
using Fdw.Services.Users.Clients.Models;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Services.Authorization.Endpoints;

/// <summary>
/// Generic base endpoint for getting roles assigned to a user.
/// </summary>
public abstract class GetUserRolesEndpointBase : Endpoint<GetUserRolesRequest, UserRolesResponse>
{
    /// <summary>Initializes a new instance of the <see cref="GetUserRolesEndpointBase"/> class.</summary>
        private readonly IRoleConfigurationProvider _roleProvider;
    private readonly IUserRoleConfigurationProvider _userRoleProvider;

    private readonly IUserConfigurationProvider _userProvider;

    /// <summary>
    /// Gets the logger instance.
    /// </summary>
    protected ILogger<GetUserRolesEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="GetUserRolesEndpointBase"/> class.</summary>
    protected GetUserRolesEndpointBase(ILogger<GetUserRolesEndpointBase> logger, IRoleConfigurationProvider roleProvider,
        IUserRoleConfigurationProvider userRoleProvider,
        IUserConfigurationProvider userProvider)
    {
        EndpointLogger = logger;
        _roleProvider = roleProvider;
        _userRoleProvider = userRoleProvider;
        _userProvider = userProvider;
    }


    /// <summary>
    /// Gets the user-role configuration provider.
    /// </summary>
    protected IUserRoleConfigurationProvider UserRoleProvider => _userRoleProvider;

    /// <summary>
    /// Gets the RBAC policy required by this endpoint. Defaults to "users:read".
    /// </summary>
    protected virtual string ReadPolicy => "users:read";

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/users/{IdOrName}/roles");
        Policies(ReadPolicy);
        ConfigureEndpoint();
    }

    /// <summary>
    /// Override to configure endpoint-specific settings (auth, summary, etc.).
    /// </summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(GetUserRolesRequest req, CancellationToken ct)
    {
        
        try
        {
            // The route takes an id OR a name; the domain provider answers each by its own overload.
            var userResult = Guid.TryParse(req.IdOrName, out var parsedUserId)
                ? await _userProvider.Get(parsedUserId, ct).ConfigureAwait(false)
                : await _userProvider.Get(req.IdOrName, ct).ConfigureAwait(false);
            if (!userResult.HasSucceeded(out var user))
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(userResult, HttpContext)).ConfigureAwait(false);
                return;
            }

            if (user is null)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<GetUserRolesEndpointBase>.GetUserRolesUserNotFound(EndpointLogger)), HttpContext)).ConfigureAwait(false);
                return;
            }

            var userId = user.Id;
            var allRolesResult = await _roleProvider.Get(ct).ConfigureAwait(false);
            if (!allRolesResult.HasSucceeded(out var allRolesResultValue))
            {
                AuthorizationEndpointLog<GetUserRolesEndpointBase>.AuthorizationReadFailed(EndpointLogger, req.IdOrName,
                    allRolesResult.CurrentMessage);
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(allRolesResult, HttpContext)).ConfigureAwait(false);
                return;
            }

            if (allRolesResultValue is null)
            {
                AuthorizationEndpointLog<GetUserRolesEndpointBase>.AuthorizationReadFailed(EndpointLogger, req.IdOrName,
                    allRolesResult.CurrentMessage);
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<GetUserRolesEndpointBase>.GetUserRolesAllRolesReturnedNothing(EndpointLogger)), HttpContext)).ConfigureAwait(false);
                return;
            }
            var allRoles = allRolesResultValue;

            var userRolesResult = await _userRoleProvider
                .Find<UserRoleImplementationConfiguration>(
                    // authz.UserRoleConfiguration.UserId is a Guid stored as VARCHAR, so comparing
                    // the TEXT makes the match depend on how each side happened to spell it. Both
                    // sides are parsed and compared as the Guids they are (FDW-532).
                    ur => Guid.TryParse(ur.UserId, out var assigned) && assigned == userId, ct)
                .ConfigureAwait(false);
            if (!userRolesResult.HasSucceeded(out var userRoles))
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(userRolesResult, HttpContext)).ConfigureAwait(false);
                return;
            }

            if (userRoles is null)
            {
                await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<GetUserRolesEndpointBase>.GetUserRolesUserRolesReturnedNothing(EndpointLogger)), HttpContext)).ConfigureAwait(false);
                return;
            }

            var roles = userRoles
                .Select(ur => allRoles.FirstOrDefault(r => r.Id == ur.RoleId)?.Name)
                .Where(name => name is not null)
                .ToList()!;

            await Send.OkAsync(new UserRolesResponse
            {
                UserId = userId,
                Roles = roles!
            }, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            AuthorizationEndpointLog<GetUserRolesEndpointBase>.OperationFailed(EndpointLogger, ex, "get user roles", req.IdOrName);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<GetUserRolesEndpointBase>.GetUserRolesFaulted(EndpointLogger)), HttpContext)).ConfigureAwait(false);
        }
    }
}

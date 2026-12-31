using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.TokenManagers.Abstractions;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Services.Authorization.Endpoints;

/// <summary>
/// Generic base endpoint for changing the description and permissions of a role of an organization (FDW-1593). Everyone who holds the
/// role is refreshed with the permissions it carries from now.
/// </summary>
public abstract class UpdateOrganizationRoleEndpointBase : Endpoint<OrganizationRoleRequest, OrganizationRoleResponse>
{
    private readonly IOrganizationRoles _roles;
    private readonly IAdministrativeAudit _audit;

    /// <summary>Gets the logger instance.</summary>
    protected ILogger<UpdateOrganizationRoleEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="UpdateOrganizationRoleEndpointBase"/> class.</summary>
    protected UpdateOrganizationRoleEndpointBase(ILogger<UpdateOrganizationRoleEndpointBase> logger, IOrganizationRoles roles, IAdministrativeAudit audit)
    {
        EndpointLogger = logger;
        _roles = roles;
        _audit = audit;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Patch("/organizations/{OrganizationId}/roles/{RoleName}");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(OrganizationRoleRequest req, CancellationToken ct)
    {
        var before = await _roles.Get(req.OrganizationId, req.RoleName, ct).ConfigureAwait(false);
        if (!before.HasSucceeded(out var beforeValue) || beforeValue is null)
        {
            await Send.ResultAsync(RoleChangeRefusal.Of(before.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        if (TryResolve<ITokenRevocationStore>() is not { } revocations)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<UpdateOrganizationRoleEndpointBase>.SignInStoreMissing(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        // Who holds the role is read before the change, so a change is never stored for people who cannot be listed (FDW-8406).
        var holders = await Holders(req.OrganizationId, beforeValue.Name, ct).ConfigureAwait(false);
        if (!holders.HasSucceeded(out var holdersValue) || holdersValue is null)
        {
            await Send.ResultAsync(RoleChangeRefusal.Of(holders.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        var changed = await _roles.Redefine(req.OrganizationId, req.RoleName, req.Description, [.. req.Permissions], ct).ConfigureAwait(false);
        if (!changed.HasSucceeded(out var changedValue) || changedValue is null)
        {
            await Send.ResultAsync(RoleChangeRefusal.Of(changed.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        var role = changedValue;

        // After the store, and on every change, so a request sent again ends what a failed one did not (FDW-8406).
        var ended = await RoleHolderSessions.End(revocations, holdersValue, role.Name, EndpointLogger, ct).ConfigureAwait(false);
        var audited = await OrganizationChangeAudit.Role(_audit, "OrganizationRoleChanged", req.OrganizationId, role.Name,
            OrganizationChangeAudit.Describe(beforeValue.Description, beforeValue.Permissions),
            OrganizationChangeAudit.Describe(role.Description, role.Permissions)).ConfigureAwait(false);
        if (!ended.IsSuccess)
        {
            var notEnded = ended.Caused(AuthorizationEndpointLog<UpdateOrganizationRoleEndpointBase>.OrganizationRoleSignInsNotEnded(EndpointLogger, role.Name, req.OrganizationId));
            Result answer = audited.IsSuccess
                ? notEnded
                : Failure.Combine([notEnded, audited.Caused(AuthorizationEndpointLog<UpdateOrganizationRoleEndpointBase>.OrganizationChangeNotAudited(EndpointLogger, "change", role.Name, req.OrganizationId, audited.CurrentMessage))]);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(answer, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (!audited.IsSuccess)
        {
            AuthorizationEndpointLog<UpdateOrganizationRoleEndpointBase>.OrganizationChangeNotAudited(EndpointLogger, "change", role.Name, req.OrganizationId, audited.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(audited, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(new OrganizationRoleResponse
        {
            Name = role.Name, Description = role.Description, IsBuiltIn = role.IsBuiltIn, Permissions = [.. role.Permissions],
        }, ct).ConfigureAwait(false);
    }

    // Everyone who holds the role in the organization.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<string>>> Holders(Guid organizationId, string roleName, CancellationToken ct)
    {
        var members = await Resolve<IOrganizationMembers>().List(organizationId, ct).ConfigureAwait(false);
        if (!members.HasSucceeded(out var membersValue) || membersValue is null)
        {
            return members.PassUp<IReadOnlyList<string>>();
        }

        return Result<IReadOnlyList<string>>.Succeeded(
            [.. membersValue.Where(member => string.Equals(member.RoleName, roleName, StringComparison.OrdinalIgnoreCase)).Select(member => member.UserId.ToString())]);
    }
}

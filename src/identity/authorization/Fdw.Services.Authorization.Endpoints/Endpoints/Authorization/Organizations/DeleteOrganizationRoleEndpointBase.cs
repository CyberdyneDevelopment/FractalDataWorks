using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Services.Authorization.Abstractions;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;

namespace Fdw.Services.Authorization.Endpoints;

/// <summary>
/// Generic base endpoint for deleting a role of an organization that nobody holds and the organization was not made with (FDW-1593).
/// </summary>
public abstract class DeleteOrganizationRoleEndpointBase : Endpoint<OrganizationRoleKeyRequest>
{
    private readonly IOrganizationRoles _roles;
    private readonly IAdministrativeAudit _audit;

    /// <summary>Gets the logger instance.</summary>
    protected ILogger<DeleteOrganizationRoleEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="DeleteOrganizationRoleEndpointBase"/> class.</summary>
    protected DeleteOrganizationRoleEndpointBase(ILogger<DeleteOrganizationRoleEndpointBase> logger, IOrganizationRoles roles, IAdministrativeAudit audit)
    {
        EndpointLogger = logger;
        _roles = roles;
        _audit = audit;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Delete("/organizations/{OrganizationId}/roles/{RoleName}");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(OrganizationRoleKeyRequest req, CancellationToken ct)
    {
        var before = await _roles.Get(req.OrganizationId, req.RoleName, ct).ConfigureAwait(false);
        if (!before.HasSucceeded(out var beforeValue) || beforeValue is null)
        {
            await Send.ResultAsync(RoleChangeRefusal.Of(before.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        var deleted = await _roles.Delete(req.OrganizationId, req.RoleName, ct).ConfigureAwait(false);
        if (deleted.IsCancelled)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(deleted, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (deleted.IsFailure)
        {
            await Send.ResultAsync(RoleChangeRefusal.Of(deleted, HttpContext)).ConfigureAwait(false);
            return;
        }

        var audited = await OrganizationChangeAudit.Role(_audit, "OrganizationRoleDeleted", req.OrganizationId, beforeValue.Name,
            OrganizationChangeAudit.Describe(beforeValue.Description, beforeValue.Permissions), null).ConfigureAwait(false);
        if (!audited.IsSuccess)
        {
            AuthorizationEndpointLog<DeleteOrganizationRoleEndpointBase>.OrganizationChangeNotAudited(EndpointLogger, "deletion", beforeValue.Name, req.OrganizationId, audited.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(audited, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }
}

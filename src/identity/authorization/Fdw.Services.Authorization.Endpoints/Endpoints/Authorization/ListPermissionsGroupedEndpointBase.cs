using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.Authorization.Configuration;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Services.Authorization.Endpoints;

/// <summary>
/// Generic base endpoint for listing permissions grouped by resource.
/// </summary>
public abstract class ListPermissionsGroupedEndpointBase : EndpointWithoutRequest<List<PermissionGroupResponse>>
{
    /// <summary>Initializes a new instance of the <see cref="ListPermissionsGroupedEndpointBase"/> class.</summary>
        private readonly IPermissionConfigurationProvider _permissionProvider;

    /// <summary>
    /// Gets the logger instance.
    /// </summary>
    protected ILogger<ListPermissionsGroupedEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="ListPermissionsGroupedEndpointBase"/> class.</summary>
    protected ListPermissionsGroupedEndpointBase(ILogger<ListPermissionsGroupedEndpointBase> logger, IPermissionConfigurationProvider permissionProvider)
    {
        EndpointLogger = logger;
        _permissionProvider = permissionProvider;
    }


    /// <summary>
    /// Gets the RBAC policy required by this endpoint. Defaults to "settings/role:read".
    /// </summary>
    protected virtual string ReadPolicy => "settings/role:read";

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/permissions/grouped");
        Policies(ReadPolicy);
        ConfigureEndpoint();
    }

    /// <summary>
    /// Override to configure endpoint-specific settings (auth, summary, etc.).
    /// </summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(CancellationToken ct)
    {
        
        AuthorizationEndpointLog<ListPermissionsGroupedEndpointBase>.ListingPermissions(EndpointLogger);

        var allPermissionsResult = await _permissionProvider.Get(ct).ConfigureAwait(false);
        if (!allPermissionsResult.HasSucceeded(out var allPermissionsResultValue))
        {
            AuthorizationEndpointLog<ListPermissionsGroupedEndpointBase>.AuthorizationReadFailed(
                EndpointLogger, "permissions", allPermissionsResult.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(allPermissionsResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (allPermissionsResultValue is null)
        {
            AuthorizationEndpointLog<ListPermissionsGroupedEndpointBase>.AuthorizationReadFailed(
                EndpointLogger, "permissions", allPermissionsResult.CurrentMessage);
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(AuthorizationEndpointLog<ListPermissionsGroupedEndpointBase>.ListPermissionsGroupedAllPermissionsReturnedNothing(EndpointLogger)), HttpContext)).ConfigureAwait(false);
            return;
        }
        var allPermissions = allPermissionsResultValue;

        var grouped = allPermissions
            .GroupBy(p => p.Domain, StringComparer.Ordinal)
            .Select(g => new PermissionGroupResponse
            {
                Domain = g.Key,
                Permissions = g.Select(p => new PermissionSummaryDto
                {
                    Id = p.Id,
                    Name = p.Name,
                    Domain = p.Domain,
                    Resource = p.Resource,
                    Action = p.Action,
                    Scope = p.Scope,
                    DisplayName = p.DisplayName,
                    Description = p.Description
                }).ToList()
            })
            .OrderBy(g => g.Domain, StringComparer.Ordinal)
            .ToList();

        AuthorizationEndpointLog<ListPermissionsGroupedEndpointBase>.ListedPermissions(EndpointLogger, grouped.Sum(g => g.Permissions.Count));

        await Send.OkAsync(grouped, ct).ConfigureAwait(false);
    }
}

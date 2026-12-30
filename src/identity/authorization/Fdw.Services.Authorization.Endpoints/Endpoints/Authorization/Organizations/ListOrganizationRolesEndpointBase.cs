using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Web.RestEndpoints.Pagination;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authorization.Endpoints;

/// <summary>
/// Generic base endpoint for listing the roles an organization defines (FDW-1593).
/// </summary>
public abstract class ListOrganizationRolesEndpointBase : Endpoint<OrganizationRequest, OrganizationRolesResponse>
{
    private readonly IOrganizationRoles _roles;

    /// <summary>Gets the logger instance.</summary>
    protected ILogger<ListOrganizationRolesEndpointBase> EndpointLogger { get; }

    /// <summary>Initializes a new instance of the <see cref="ListOrganizationRolesEndpointBase"/> class.</summary>
    protected ListOrganizationRolesEndpointBase(ILogger<ListOrganizationRolesEndpointBase> logger, IOrganizationRoles roles)
    {
        EndpointLogger = logger;
        _roles = roles;
    }

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/organizations/{OrganizationId}/roles");
        ConfigureEndpoint();
    }

    /// <summary>Override to configure endpoint-specific settings (policy, summary, tags).</summary>
    protected abstract void ConfigureEndpoint();

    /// <inheritdoc />
    public override async Task HandleAsync(OrganizationRequest req, CancellationToken ct)
    {
        var listed = await Listed(req.OrganizationId, ct).ConfigureAwait(false);
        if (!listed.HasSucceeded(out var listedValue) || listedValue is null)
        {
            await Send.ResultAsync(RoleChangeRefusal.Of(listed.PassUp(), HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(new OrganizationRolesResponse
        {
            Roles = [.. listedValue.Select(role => new OrganizationRoleResponse
            {
                Name = role.Name, Description = role.Description, IsBuiltIn = role.IsBuiltIn, Permissions = [.. role.Permissions],
            })],
        }, ct).ConfigureAwait(false);
    }

    // The roles of the organization the request's search selects: ?q= finds text in a role's name and description, as far as the DescriptionSearchReach
    // setting reaches, in the one query that reads the roles (FDW-8147), and ?match= says how. A search the request states wrongly is refused before anything is read.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<OrganizationRoleView>>> Listed(Guid organizationId, CancellationToken ct)
    {
        var search = ListSearch.Parse(HttpContext, EndpointLogger);
        return !search.HasSucceeded(out var searchValue) || searchValue is not { } asked
            ? search.PassUp<IReadOnlyList<OrganizationRoleView>>()
            : await _roles.List(organizationId, asked.Search, ct).ConfigureAwait(false);
    }
}

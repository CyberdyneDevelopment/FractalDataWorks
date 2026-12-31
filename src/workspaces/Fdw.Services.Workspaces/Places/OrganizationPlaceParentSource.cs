using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Workspaces.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>
/// The place above an organization is its tenant, which the organization's own configuration names (FDW-2538).
/// </summary>
public sealed class OrganizationPlaceParentSource : IPlaceParentSource
{
    private readonly IOrganizationConfigurationProvider _organizations;
    private readonly ILogger<OrganizationPlaceParentSource> _logger;

    /// <summary>Initializes a new instance of the <see cref="OrganizationPlaceParentSource"/> class.</summary>
    /// <param name="organizations">Reads the organizations.</param>
    /// <param name="logger">The logger.</param>
    public OrganizationPlaceParentSource(IOrganizationConfigurationProvider organizations, ILogger<OrganizationPlaceParentSource>? logger)
    {
        _organizations = organizations;
        _logger = logger ?? NullLogger<OrganizationPlaceParentSource>.Instance;
    }

    /// <inheritdoc />
    public string Kind => PlaceKinds.Organization;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<PlaceRef?>> Above(Guid placeId, CancellationToken cancellationToken = default)
    {
        var organization = await _organizations.Get(placeId, cancellationToken).ConfigureAwait(false);
        if (!organization.HasSucceeded(out var organizationValue))
            return organization.PassUp<PlaceRef?>();

        return organizationValue is { } found
            ? Result<PlaceRef?>.Succeeded(new PlaceRef(PlaceKinds.Tenant, found.TenantId))
            : Failure.From(PlaceAncestryLog<OrganizationPlaceParentSource>.OrganizationNotFound(_logger, placeId.ToString("D")));
    }
}

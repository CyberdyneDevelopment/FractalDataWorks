using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Workspaces.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>
/// The default <see cref="IPlaceNames"/>: the name of an organization is read from the organization's configuration and the name of a workspace from the
/// workspace's own record (FDW-2620). A place that does not exist, or was deleted, has no name; the tenant is not named here, since the tenant's version is
/// shown under the definition's plain name.
/// </summary>
public sealed class PlaceNames : IPlaceNames
{
    private readonly IOrganizationConfigurationProvider _organizations;
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly ILogger<PlaceNames> _logger;

    /// <summary>Initializes a new instance of the <see cref="PlaceNames"/> class.</summary>
    /// <param name="organizations">Reads the organizations.</param>
    /// <param name="workspaces">Reads the workspaces.</param>
    /// <param name="logger">The logger.</param>
    public PlaceNames(IOrganizationConfigurationProvider organizations, IWorkspaceConfigurationProvider workspaces, ILogger<PlaceNames>? logger)
    {
        _organizations = organizations;
        _workspaces = workspaces;
        _logger = logger ?? NullLogger<PlaceNames>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<string>> Get(string placeKind, Guid placeId, CancellationToken cancellationToken = default)
    {
        if (string.Equals(placeKind, PlaceKinds.Organization, StringComparison.Ordinal))
        {
            var organization = await _organizations.Get(placeId, cancellationToken).ConfigureAwait(false);
            if (!organization.HasSucceeded(out var organizationValue))
            {
                return organization.PassUp<string>();
            }

            return organizationValue is { } found
                ? Result<string>.Succeeded(found.Name)
                : Failure.From(PlaceAncestryLog<PlaceNames>.OrganizationNotFound(_logger, placeId.ToString("D")));
        }

        if (string.Equals(placeKind, PlaceKinds.Workspace, StringComparison.Ordinal))
        {
            var workspace = await _workspaces.Get(placeId, ConfigurationLevels.RecordOnly, cancellationToken).ConfigureAwait(false);
            if (!workspace.HasSucceeded(out var workspaceValue))
            {
                return workspace.PassUp<string>();
            }

            return workspaceValue is { IsDeleted: false } found
                ? Result<string>.Succeeded(found.Name)
                : Failure.From(PlaceAncestryLog<PlaceNames>.WorkspaceNotFound(_logger, placeId.ToString("D")));
        }

        return Failure.From(PlaceAncestryLog<PlaceNames>.NoScopeName(_logger, placeKind));
    }
}

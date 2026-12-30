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
/// The place above a workspace is the organization its configuration names, or its tenant when it names none (FDW-2338). A workspace that names
/// neither sits nowhere in the tree, which is a fault in the configuration and is not answered with a guess.
/// </summary>
public sealed class WorkspacePlaceParentSource : IPlaceParentSource
{
    private readonly IWorkspaceConfigurationProvider _workspaces;
    private readonly ILogger<WorkspacePlaceParentSource> _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspacePlaceParentSource"/> class.</summary>
    /// <param name="workspaces">Reads the workspaces.</param>
    /// <param name="logger">The logger.</param>
    public WorkspacePlaceParentSource(IWorkspaceConfigurationProvider workspaces, ILogger<WorkspacePlaceParentSource>? logger)
    {
        _workspaces = workspaces;
        _logger = logger ?? NullLogger<WorkspacePlaceParentSource>.Instance;
    }

    /// <inheritdoc />
    public string Kind => PlaceKinds.Workspace;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<PlaceRef?>> Above(Guid placeId, CancellationToken cancellationToken = default)
    {
        var read = await _workspaces.Get(placeId, ConfigurationLevels.RecordOnly, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
            return read.PassUp<PlaceRef?>();

        if (readValue is not { IsDeleted: false } workspace)
            return Failure.From(PlaceAncestryLog<WorkspacePlaceParentSource>.WorkspaceNotFound(_logger, placeId.ToString("D")));

        // A workspace is always in an organization (FDW-3668); a row that names none is data nothing has migrated, and it fails here
        // rather than being read as sitting directly under its tenant.
        return workspace.OrganizationId != Guid.Empty
            ? Result<PlaceRef?>.Succeeded(new PlaceRef(PlaceKinds.Organization, workspace.OrganizationId))
            : Failure.From(PlaceAncestryLog<WorkspacePlaceParentSource>.WorkspaceSitsNowhere(_logger, placeId.ToString("D")));
    }
}

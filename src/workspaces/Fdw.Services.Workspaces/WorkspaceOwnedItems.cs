using System.Collections.Generic;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>Tells which of a workspace's resource rows are owned items whose release is decided (FDW-8121).</summary>
public static class WorkspaceOwnedItems
{
    /// <summary>The rows by which the workspace owns something whose release is decided.</summary>
    /// <param name="workspaceName">The workspace, for messages.</param>
    /// <param name="resources">Resource rows of the workspace.</param>
    /// <param name="logger">The logger a row that cannot be judged is reported to.</param>
    /// <returns>The rows; a failure when an owned row is of a kind this host does not know, so whether its release is decided cannot be told.</returns>
    public static IGenericResult<IReadOnlyList<WorkspaceResourceConfiguration>> Decided(
        string workspaceName, IEnumerable<WorkspaceResourceConfiguration> resources, ILogger? logger)
    {
        var owns = WorkspaceResourceRelationships.ByName("Owns").Name;
        var decided = new List<WorkspaceResourceConfiguration>();
        foreach (var resource in resources)
        {
            if (!string.Equals(resource.Relationship, owns, System.StringComparison.Ordinal)) continue;

            var kind = WorkspaceResourceKinds.ByName(resource.ResourceType);
            if (ReferenceEquals(kind, WorkspaceResourceKinds.NotFound))
            {
                return GenericResult<IReadOnlyList<WorkspaceResourceConfiguration>>.Failure(
                    WorkspaceOwnedItemGateLog.KindUnknown(logger ?? NullLogger.Instance, workspaceName, resource.ResourceType));
            }

            if (kind.ReleaseIsDecided) decided.Add(resource);
        }

        return GenericResult<IReadOnlyList<WorkspaceResourceConfiguration>>.Success(decided);
    }
}

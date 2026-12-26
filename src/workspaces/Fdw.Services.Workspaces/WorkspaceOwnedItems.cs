using System.Collections.Generic;
using System.Globalization;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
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
    /// <returns>The rows; <c>WorkspaceOwnedItemTypeUnknown</c> when an owned row is of a type this host does not have.</returns>
    public static IGenericResult<IReadOnlyList<WorkspaceResourceConfiguration>> Decided(
        string workspaceName, IEnumerable<WorkspaceResourceConfiguration> resources, ILogger? logger)
    {
        var owns = WorkspaceResourceRelationships.ByName("Owns").Name;
        var decided = new List<WorkspaceResourceConfiguration>();
        foreach (var resource in resources)
        {
            if (!string.Equals(resource.Relationship, owns, System.StringComparison.Ordinal)) continue;

            var kind = WorkspaceItemTypes.ByName(resource.ResourceType);
            if (ReferenceEquals(kind, WorkspaceItemTypes.NotFound))
            {
                return GenericResult<IReadOnlyList<WorkspaceResourceConfiguration>>.Failure(
                    WorkspacesResultCodes.ByName("WorkspaceOwnedItemTypeUnknown"), logger ?? NullLogger.Instance,
                    ResultDetails.Create(
                        "name", workspaceName, "itemType", resource.ResourceType,
                        "item", resource.ResourceId.ToString("D", CultureInfo.InvariantCulture))
                        .With("link", resource.Id.ToString("D", CultureInfo.InvariantCulture)));
            }

            if (kind.ReleaseIsDecided) decided.Add(resource);
        }

        return GenericResult<IReadOnlyList<WorkspaceResourceConfiguration>>.Success(decided);
    }
}

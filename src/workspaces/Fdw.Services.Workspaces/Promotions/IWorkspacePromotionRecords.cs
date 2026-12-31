using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>Reads the records of promotions, as the caller (FDW-8982).</summary>
/// <remarks>
/// A record is written in the unit of the promotion, under the workspace the item moved into. The reads go through the same row-level policy as a workspace's resources, so
/// the caller sees the records of the workspaces they may see. Newest first; records of one instant (a set promoted in one unit) by Id, greatest first.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IWorkspacePromotionRecords
{
    /// <summary>Reads every record of one item, across workspaces.</summary>
    /// <param name="resourceType">The item's kind.</param>
    /// <param name="resourceId">The item's Id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The records, newest first; the failure of the read, passed up as it is.</returns>
    Task<Result<IReadOnlyList<WorkspacePromotionRecord>>> Of(string resourceType, Guid resourceId, CancellationToken cancellationToken = default);

    /// <summary>Reads the records of the items that moved into a workspace.</summary>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The records, newest first; the failure of the read, passed up as it is.</returns>
    Task<Result<IReadOnlyList<WorkspacePromotionRecord>>> Into(Guid workspaceId, CancellationToken cancellationToken = default);

    /// <summary>Reads the records of the items that left a workspace.</summary>
    /// <param name="workspaceId">The workspace.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The records, newest first; the failure of the read, passed up as it is.</returns>
    Task<Result<IReadOnlyList<WorkspacePromotionRecord>>> From(Guid workspaceId, CancellationToken cancellationToken = default);
}

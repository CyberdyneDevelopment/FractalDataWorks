using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>Moves finished items from a Data Development workspace into a Permanent one, in one unit of work, and says what moved (FDW-8982).</summary>
/// <remarks>
/// A promotion is a move, never a copy: each item keeps its Id, so its versions, lineage, tags and grants, which all key on the Id, are not touched. The whole
/// set is judged before anything is written, every refusal is listed in one answer, and the set is written in one unit, so one refusal moves nothing.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IWorkspacePromotion
{
    /// <summary>Promotes a set of items.</summary>
    /// <param name="sourceName">The workspace the items are owned by.</param>
    /// <param name="request">The target workspace and the items.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// The record written for each item; otherwise every refusal found, each with its own code, or the failure of a read, the access policy or the owner gate, passed
    /// up as it is.
    /// </returns>
    Task<Result<IReadOnlyList<WorkspacePromotionRecord>>> Promote(
        string sourceName, PromotionRequest request, CancellationToken cancellationToken = default);

    /// <summary>Reads what a workspace received by promotion and what left it.</summary>
    /// <param name="workspaceName">The workspace.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The records of both; the policy's refusal when the caller may not read the workspace, passed up as it is.</returns>
    Task<Result<PromotionListing>> List(string workspaceName, CancellationToken cancellationToken = default);
}

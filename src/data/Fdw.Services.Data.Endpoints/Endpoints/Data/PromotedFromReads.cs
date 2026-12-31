using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Workspaces;

namespace Fdw.Services.Data.Endpoints;

/// <summary>Fills in where a read thing came from, for every endpoint that answers one data set, data store or container (FDW-8984).</summary>
/// <remarks>
/// One place asks <see cref="IPromotionSources"/>, so the three reads cannot answer differently. A source workspace the caller may not view is not named
/// by the service; this helper only carries the answer.
/// </remarks>
internal static class PromotedFromReads
{
    /// <summary>Asks where one thing came from and sets it on the answer.</summary>
    /// <param name="sources">Reads the promotion record.</param>
    /// <param name="resourceType">The thing's kind, a <c>WorkspaceItemTypes</c> name.</param>
    /// <param name="answer">The answer about the thing.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Success; the failure of the read, passed up as it was.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result> Show(IPromotionSources sources, string resourceType, IPromotedFromAnswer answer, CancellationToken cancellationToken)
    {
        var promoted = await sources.PromotedFrom(resourceType, answer.Id, cancellationToken).ConfigureAwait(false);
        if (!promoted.HasSucceeded(out var promotedValue)) return promoted.PassUp();

        answer.PromotedFrom = promotedValue;
        return Result.Succeeded();
    }
}

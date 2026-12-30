using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>One reason a promotion is refused, judged over the whole set before anything is written (FDW-8982).</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IPromotionRefusal : ITypeOption<int, PromotionRefusalBase>
{
    /// <summary>Gets the place of this refusal among the others: refusals are judged, and listed, in this order.</summary>
    int Order { get; }

    /// <summary>Judges the set.</summary>
    /// <param name="judgement">The workspaces, the items and what the movers read.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// The refusals found, each a failure that carries its own code and message; none when the set passes. A failure when something the judgement reads cannot be read,
    /// which is passed up as it is and is never a refusal.
    /// </returns>
    Task<Result<IReadOnlyList<Result>>> Judge(PromotionJudgement judgement, CancellationToken cancellationToken = default);
}

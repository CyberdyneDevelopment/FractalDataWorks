using System.Collections.Generic;
using Fdw.Results;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>The one way a refusal answers: the refusals it found, as a success of the judgement (FDW-8982).</summary>
public static class PromotionRefusalResults
{
    /// <summary>Answers the refusals a judgement found; an empty list is a set that passes it.</summary>
    /// <param name="found">The refusals.</param>
    /// <returns>The judgement's answer.</returns>
    [ReturnsResultCodes]
    public static Result<IReadOnlyList<Result>> Found(IReadOnlyList<Result> found) =>
        Result<IReadOnlyList<Result>>.Succeeded(found);
}

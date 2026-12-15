using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>Puts a set of prepared items in the order they are written: an item the set carries comes before the item that reaches it (FDW-8983).</summary>
/// <remarks>
/// The order is the reach each mover states, never an order of kinds written here, so a kind a package adds is ordered by what it says it reaches. The order is stable:
/// items that reach nothing the set carries keep the order the request gave them.
/// </remarks>
internal static class PromotionOrder
{
    /// <summary>Orders the items.</summary>
    /// <param name="moves">The prepared items, in the order the request gave them.</param>
    /// <param name="sourceName">The workspace they leave, for the refusal.</param>
    /// <param name="logger">The logger the refusal writes to.</param>
    /// <returns>The items in write order; a <c>PromotionRequestInvalid</c> failure when the items reach each other in a circle.</returns>
    internal static IGenericResult<IReadOnlyList<PreparedPromotionItem>> ByReach(IReadOnlyList<PreparedPromotionItem> moves, string sourceName, ILogger logger)
    {
        List<PreparedPromotionItem> ordered = [];
        List<PreparedPromotionItem> remaining = [.. moves];
        while (remaining.Count > 0)
        {
            var next = remaining.FirstOrDefault(move => move.Move.Reaches.All(reached => !Carries(remaining, move, reached)));
            if (next is null)
            {
                return GenericResult<IReadOnlyList<PreparedPromotionItem>>.Failure(
                    WorkspacesResultCodes.ByName("PromotionRequestInvalid"), logger,
                    ResultDetails.Create("name", sourceName, "reason", "its items reach each other in a circle, so none can be written first"));
            }

            ordered.Add(next);
            remaining.Remove(next);
        }

        return GenericResult<IReadOnlyList<PreparedPromotionItem>>.Success(ordered);
    }

    // Whether what the move reaches is one of the items still to be written, other than the move itself.
    private static bool Carries(List<PreparedPromotionItem> remaining, PreparedPromotionItem move, PromotionDependency reached) =>
        remaining.Any(other => !ReferenceEquals(other, move) && ReferenceEquals(other.Item.Kind, reached.Kind) && other.Item.Id == reached.Id);
}

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Workspaces.Results;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>Refuses an item that reads something the source owns and the set does not carry: <c>PromotionDependencyLeftBehind</c>, each one listed.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PromotionRefusals), "DependencyLeftBehind")]
public sealed class DependencyPromotionRefusal : PromotionRefusalBase
{
    /// <summary>Initializes a new instance of the <see cref="DependencyPromotionRefusal"/> class.</summary>
    public DependencyPromotionRefusal()
        : base("DependencyLeftBehind", 60)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<IReadOnlyList<Result>>> Judge(PromotionJudgement judgement, CancellationToken cancellationToken = default)
    {
        var prepared = await judgement.Prepared(cancellationToken).ConfigureAwait(false);
        if (!prepared.HasSucceeded(out var preparedValue) || preparedValue is not { } items)
            return prepared.PassUp<IReadOnlyList<Result>>();

        return PromotionRefusalResults.Found(
            [.. items.SelectMany(item => item.Move.Reaches.Where(reached => LeftBehind(judgement, reached)).Select(reached => Failure.From(
                WorkspacesResultCodes.ByName("PromotionDependencyLeftBehind"), judgement.Logger,
                ResultDetails.Create("name", judgement.Source.Name, "kind", item.Item.Kind.Name, "label", item.Move.Label)
                    .With("dependencyKind", reached.Kind.Name)
                    .With("dependency", reached.Label))))]);
    }

    // The source owns it, and the set does not carry it.
    private static bool LeftBehind(PromotionJudgement judgement, PromotionDependency reached) =>
        !judgement.Items.Any(item => ReferenceEquals(item.Kind, reached.Kind) && item.Id == reached.Id)
        && judgement.OwnsRow(new PromotionItem(reached.Kind, reached.Id)) is not null;
}

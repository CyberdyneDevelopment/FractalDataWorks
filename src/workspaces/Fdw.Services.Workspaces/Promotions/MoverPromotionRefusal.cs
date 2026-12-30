using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>Reports what each kind's own mover refuses of its item: a data set whose stored owner is not the source, or one the caller may not update.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PromotionRefusals), "MoverRefusals")]
public sealed class MoverPromotionRefusal : PromotionRefusalBase
{
    /// <summary>Initializes a new instance of the <see cref="MoverPromotionRefusal"/> class.</summary>
    public MoverPromotionRefusal()
        : base("MoverRefusals", 50)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<IReadOnlyList<Result>>> Judge(PromotionJudgement judgement, CancellationToken cancellationToken = default)
    {
        var prepared = await judgement.Prepared(cancellationToken).ConfigureAwait(false);
        return !prepared.HasSucceeded(out var preparedValue) || preparedValue is not { } items

            ? prepared.PassUp<IReadOnlyList<Result>>()
            : PromotionRefusalResults.Found([.. items.SelectMany(item => item.Move.Refusals)]);
    }
}

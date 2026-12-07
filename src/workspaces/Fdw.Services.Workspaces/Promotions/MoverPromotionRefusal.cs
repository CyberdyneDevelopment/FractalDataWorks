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
    public override async Task<IGenericResult<IReadOnlyList<IGenericResult>>> Judge(PromotionJudgement judgement, CancellationToken cancellationToken = default)
    {
        var prepared = await judgement.Prepared(cancellationToken).ConfigureAwait(false);
        return prepared.IsFailure || prepared.Value is not { } items
            ? prepared.ToNewResult<IReadOnlyList<IGenericResult>>()
            : PromotionRefusalResults.Found([.. items.SelectMany(item => item.Move.Refusals)]);
    }
}

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Workspaces.Results;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>Refuses an item whose kind states it cannot be promoted: <c>PromotionKindNotPromotable</c>.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PromotionRefusals), "ItemPromotable")]
public sealed class ItemPromotablePromotionRefusal : PromotionRefusalBase
{
    /// <summary>Initializes a new instance of the <see cref="ItemPromotablePromotionRefusal"/> class.</summary>
    public ItemPromotablePromotionRefusal()
        : base("ItemPromotable", 30)
    {
    }

    /// <inheritdoc />
    public override Task<IGenericResult<IReadOnlyList<IGenericResult>>> Judge(PromotionJudgement judgement, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(PromotionRefusalResults.Found(
            [.. judgement.Items.Where(item => !item.Kind.CanBePromoted).Select(item => GenericResult.Failure(
                WorkspacesResultCodes.ByName("PromotionKindNotPromotable"), judgement.Logger,
                ResultDetails.Create("name", judgement.Source.Name, "kind", item.Kind.Name, "id", item.Id.ToString("D"))))]));
    }
}

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Workspaces.Results;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>Refuses an item the source holds no current <c>Owns</c> row for: <c>PromotionItemNotOwned</c>.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PromotionRefusals), "ItemOwned")]
public sealed class ItemOwnedPromotionRefusal : PromotionRefusalBase
{
    /// <summary>Initializes a new instance of the <see cref="ItemOwnedPromotionRefusal"/> class.</summary>
    public ItemOwnedPromotionRefusal()
        : base("ItemOwned", 40)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes]
    public override Task<Result<IReadOnlyList<Result>>> Judge(PromotionJudgement judgement, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(PromotionRefusalResults.Found(
            [.. judgement.Items.Where(item => judgement.OwnsRow(item) is null).Select(item => Failure.From(
                WorkspacesResultCodes.ByName("PromotionItemNotOwned"), judgement.Logger,
                ResultDetails.Create("name", judgement.Source.Name, "kind", item.Kind.Name, "id", item.Id.ToString("D"))))]));
    }
}

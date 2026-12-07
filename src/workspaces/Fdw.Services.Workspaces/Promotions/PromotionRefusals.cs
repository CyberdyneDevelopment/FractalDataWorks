using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>The reasons a promotion is refused, each judged over the whole set (FDW-8982).</summary>
/// <remarks>
/// A package adds a refusal by declaring one <see cref="PromotionRefusalBase"/> option; the promotion service runs every option and lists every refusal in one answer.
/// </remarks>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(PromotionRefusalBase), typeof(IPromotionRefusal), typeof(PromotionRefusals))]
public abstract partial class PromotionRefusals : TypeCollectionBase<PromotionRefusalBase, IPromotionRefusal>
{
}

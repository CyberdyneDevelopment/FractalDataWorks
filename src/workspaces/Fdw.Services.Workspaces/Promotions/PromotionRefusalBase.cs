using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>Base for the reasons a promotion is refused (FDW-8982).</summary>
/// <remarks>
/// No id is passed: <see cref="TypeOptionBase{TBase}"/> derives one from the option's fully qualified type name, so a package outside this one adds a refusal by
/// declaring one class, and no central list is edited.
/// </remarks>
public abstract class PromotionRefusalBase : TypeOptionBase<PromotionRefusalBase>, IPromotionRefusal
{
    /// <summary>Initializes a new instance of the <see cref="PromotionRefusalBase"/> class.</summary>
    /// <param name="name">The option name.</param>
    /// <param name="order">The place of this refusal among the others.</param>
    protected PromotionRefusalBase(string name, int order)
        : base(name)
    {
        Order = order;
    }

    /// <inheritdoc />
    public int Order { get; }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<IReadOnlyList<Result>>> Judge(PromotionJudgement judgement, CancellationToken cancellationToken = default);
}

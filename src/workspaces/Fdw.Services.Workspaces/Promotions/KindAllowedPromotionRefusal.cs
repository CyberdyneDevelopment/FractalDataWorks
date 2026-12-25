using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Workspaces.Results;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>
/// Refuses a promotion between workspaces that are not set for it: <c>PromotionKindNotAllowed</c> when the source holds no development work or the target
/// accepts no promotions.
/// </summary>
/// <remarks>Each workspace states both settings itself (<see cref="IWorkspaceImplementationConfiguration.HoldsDevelopmentWork"/> and <see cref="IWorkspaceImplementationConfiguration.AcceptsPromotions"/>).</remarks>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PromotionRefusals), "KindAllowed")]
public sealed class KindAllowedPromotionRefusal : PromotionRefusalBase
{
    /// <summary>Initializes a new instance of the <see cref="KindAllowedPromotionRefusal"/> class.</summary>
    public KindAllowedPromotionRefusal()
        : base("KindAllowed", 10)
    {
    }

    /// <inheritdoc />
    public override Task<IGenericResult<IReadOnlyList<IGenericResult>>> Judge(PromotionJudgement judgement, CancellationToken cancellationToken = default)
    {
        List<IGenericResult> refusals = [];
        if (!judgement.Source.HoldsDevelopmentWork)
            refusals.Add(Refuse(judgement, $"workspace '{judgement.Source.Name}' holds no development work to promote"));
        if (!judgement.Target.AcceptsPromotions)
            refusals.Add(Refuse(judgement, $"workspace '{judgement.Target.Name}' accepts no promotions"));

        return Task.FromResult(PromotionRefusalResults.Found(refusals));
    }

    private static IGenericResult Refuse(PromotionJudgement judgement, string reason) =>
        GenericResult.Failure(
            WorkspacesResultCodes.ByName("PromotionKindNotAllowed"), judgement.Logger,
            ResultDetails.Create("name", judgement.Source.Name, "target", judgement.Target.Name, "reason", reason));
}

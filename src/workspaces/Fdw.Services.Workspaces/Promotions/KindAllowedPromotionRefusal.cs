using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>
/// Refuses a promotion whose workspaces are not of types that allow it: <c>PromotionKindNotAllowed</c> when the source holds no development work or the target
/// accepts no promotions.
/// </summary>
/// <remarks>
/// The rule is the types' own (<see cref="IWorkspacePromotionShape.MayPromoteInto"/>, decided by the two properties each type states), read through <see cref="WorkspaceTypeReader"/>,
/// so no workspace type is named here. A workspace whose implementation is no registered type fails the judgement with <c>WorkspaceImplementationUnregistered</c>, as the reader gives it.
/// </remarks>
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
        var source = WorkspaceTypeReader.Read(judgement.Source, judgement.Logger);
        if (source.IsFailure || source.Value is not { } sourceType)
            return Task.FromResult(source.ToNewResult<IReadOnlyList<IGenericResult>>());

        var target = WorkspaceTypeReader.Read(judgement.Target, judgement.Logger);
        if (target.IsFailure || target.Value is not { } targetType)
            return Task.FromResult(target.ToNewResult<IReadOnlyList<IGenericResult>>());

        List<IGenericResult> refusals = [];
        if (!sourceType.MayPromoteInto(targetType))
        {
            if (!sourceType.HoldsDevelopmentWork)
                refusals.Add(Refuse(judgement, $"workspace '{judgement.Source.Name}' is of the type {sourceType.Name}, which holds no development work to promote"));

            if (!targetType.AcceptsPromotions)
                refusals.Add(Refuse(judgement, $"workspace '{judgement.Target.Name}' is of the type {targetType.Name}, which accepts no promotions"));
        }

        return Task.FromResult(PromotionRefusalResults.Found(refusals));
    }

    private static IGenericResult Refuse(PromotionJudgement judgement, string reason) =>
        GenericResult.Failure(
            WorkspacesResultCodes.ByName("PromotionKindNotAllowed"), judgement.Logger,
            ResultDetails.Create("name", judgement.Source.Name, "target", judgement.Target.Name, "reason", reason));
}

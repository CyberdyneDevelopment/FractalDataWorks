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
/// Refuses a target that cannot receive a promotion: <c>PromotionTargetNotAcceptable</c> when it is not Active, belongs to another tenant or another
/// organization, or is the source itself.
/// </summary>
/// <remarks>
/// Another organization is refused because document records and links are keyed per organization: a promotion across organizations would leave a promoted
/// item's documents behind.
/// </remarks>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PromotionRefusals), "TargetAcceptable")]
public sealed class TargetAcceptablePromotionRefusal : PromotionRefusalBase
{
    /// <summary>Initializes a new instance of the <see cref="TargetAcceptablePromotionRefusal"/> class.</summary>
    public TargetAcceptablePromotionRefusal()
        : base("TargetAcceptable", 20)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes]
    public override Task<Result<IReadOnlyList<Result>>> Judge(PromotionJudgement judgement, CancellationToken cancellationToken = default)
    {
        List<Result> refusals = [];
        if (judgement.Target.Id == judgement.Source.Id)
            refusals.Add(Refuse(judgement, "it is the workspace the items are in"));

        if (!ReferenceEquals(WorkspaceStatuses.ByName(judgement.Target.Status), WorkspaceStatuses.Active))
            refusals.Add(Refuse(judgement, $"it is {judgement.Target.Status}, not Active"));

        if (judgement.Target.TenantId != judgement.Source.TenantId)
            refusals.Add(Refuse(judgement, "it belongs to another tenant"));

        if (judgement.Target.OrganizationId != judgement.Source.OrganizationId)
            refusals.Add(Refuse(judgement, "it belongs to another organization, and a promoted item's documents are kept per organization"));

        return Task.FromResult(PromotionRefusalResults.Found(refusals));
    }

    [ReturnsResultCodes(20021)]
    private static Result Refuse(PromotionJudgement judgement, string reason) =>
        Failure.From(
            WorkspacesResultCodes.ByName("PromotionTargetNotAcceptable"), judgement.Logger,
            ResultDetails.Create("name", judgement.Source.Name, "target", judgement.Target.Name, "reason", reason));
}

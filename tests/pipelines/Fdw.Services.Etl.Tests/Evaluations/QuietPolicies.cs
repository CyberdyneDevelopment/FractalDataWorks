using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;

namespace Fdw.Services.Etl.Tests.Evaluations;

/// <summary>
/// The policies a test scope holds when the test is not about them (FDW-9493): every policy acts and does nothing, every rule's policy can act, and no hold is open. A test
/// about holds registers its own after this one.
/// </summary>
internal sealed class QuietPolicies : IPolicies
{
    public Task<Result> Act(Guid policyId, PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Succeeded());

    public Task<Result<Policy>> Get(Guid policyId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("A test that reads a policy registers policies of its own.");

    public Task<Result<IReadOnlyList<PolicyHold>>> HoldsAt(IEvaluationSubjectKind subjectKind, Guid subjectId, Guid tenantId, DateTimeOffset at, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<IReadOnlyList<PolicyHold>>.Succeeded([]));

    public Task<Result> CheckRules(IEvaluationType type, string evaluationName, IReadOnlyList<Guid> rulePolicies, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result.Succeeded());
}

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>The policies (FDW-9493): read one, have one act, and read the holds open on a subject.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IPolicies
{
    /// <summary>Has a policy act for a rule that fired.</summary>
    /// <param name="policyId">The policy the rule refers to.</param>
    /// <param name="firing">The rule that fired and what it read.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success when it acted; a failure when the policy is not found, cannot act on the subject, or failed.</returns>
    Task<Result> Act(Guid policyId, PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken = default);

    /// <summary>Reads a policy with its type and typed configuration.</summary>
    /// <param name="policyId">The policy.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The policy; <c>PolicyNotFound</c> when there is none.</returns>
    Task<Result<Policy>> Get(Guid policyId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reads the holds open on a subject at a time. It takes the subject's kind, Id and tenant, not a subject record (FDW-9589): a caller that asks before anything is
    /// measured, such as a schedule's fire before it runs, has none of the facts a record carries.
    /// </summary>
    /// <param name="subjectKind">Where the subject's evaluations are attached.</param>
    /// <param name="subjectId">The subject's Id in its domain table.</param>
    /// <param name="tenantId">The tenant the subject belongs to.</param>
    /// <param name="at">The time the holds are read at.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The open holds; empty when none is.</returns>
    Task<Result<IReadOnlyList<PolicyHold>>> HoldsAt(IEvaluationSubjectKind subjectKind, Guid subjectId, Guid tenantId, DateTimeOffset at, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks the rules of an evaluation before it is saved (FDW-9493, FDW-9546): each rule's policy exists (<c>PolicyNotFound</c>) and its type acts on at least one of the
    /// subjects the evaluation's type judges (<c>PolicyCannotActOnSubject</c>). The first rule refused stops the check.
    /// </summary>
    /// <param name="type">The evaluation's type.</param>
    /// <param name="evaluationName">The evaluation's name, for the refusal.</param>
    /// <param name="rulePolicies">The Id of each rule's policy, in the order of the rules.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success when every rule's policy can act; otherwise the refusal of the first rule that cannot.</returns>
    Task<Result> CheckRules(IEvaluationType type, string evaluationName, IReadOnlyList<Guid> rulePolicies, CancellationToken cancellationToken = default);
}

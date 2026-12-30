using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Escalation;

/// <summary>
/// Service for managing escalation policies.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IEscalationService
{
    /// <summary>
    /// Gets an escalation policy by ID.
    /// </summary>
    /// <param name="policyId">The policy ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The escalation policy.</returns>
    Task<Result<IEscalationPolicy>> GetPolicy(
        Guid policyId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets every escalation policy, enabled or not (FDW-4874). Each carries <see cref="IEscalationPolicy.IsEnabled"/>, so a caller that lists policies shows their state.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of all escalation policies.</returns>
    Task<Result<IReadOnlyList<IEscalationPolicy>>> GetAllPolicies(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the escalation policies that are enabled (FDW-4874): the read the alert engine's pass uses. A policy that is not enabled is not read in full.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of the enabled escalation policies.</returns>
    Task<Result<IReadOnlyList<IEscalationPolicy>>> GetEnabledPolicies(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the applicable escalation policy for a workflow.
    /// </summary>
    /// <param name="workflowId">The workflow ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The escalation policy, or null if none applies.</returns>
    Task<Result<IEscalationPolicy?>> GetPolicyForWorkflow(
        Guid workflowId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the applicable escalation policy for a schedule.
    /// </summary>
    /// <param name="scheduleId">The schedule ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The escalation policy, or null if none applies.</returns>
    Task<Result<IEscalationPolicy?>> GetPolicyForSchedule(
        Guid scheduleId,
        CancellationToken cancellationToken = default);

    /// <summary>Reads the tenant a policy belongs to.</summary>
    /// <param name="policyId">The policy's durable Id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The tenant; a failure when the policy or its tenant cannot be read.</returns>
    Task<Result<Guid>> TenantOf(Guid policyId, CancellationToken cancellationToken = default);
}

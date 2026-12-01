using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;

namespace Fdw.Operations.Abstractions.Escalation;

/// <summary>
/// Service for managing escalation policies.
/// </summary>
public interface IEscalationService
{
    /// <summary>
    /// Gets an escalation policy by ID.
    /// </summary>
    /// <param name="policyId">The policy ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The escalation policy.</returns>
    Task<IGenericResult<IEscalationPolicy>> GetPolicy(
        Guid policyId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets every escalation policy, enabled or not (FDW-4874). Each carries <see cref="IEscalationPolicy.IsEnabled"/>, so a caller that lists policies shows their state.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of all escalation policies.</returns>
    Task<IGenericResult<IReadOnlyList<IEscalationPolicy>>> GetAllPolicies(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the escalation policies a filter on their domain rows selects, enabled or not, in the one query that reads them (FDW-8147): what the policy list
    /// asks for with <c>?q=</c>, which searches names only, and <c>?id=</c>. Each carries <see cref="IEscalationPolicy.IsEnabled"/>.
    /// </summary>
    /// <param name="filter">Which policies, by fields of the domain record (<c>Name</c>, <c>Id</c>); null for all.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The policies the filter selects, or the failure of the read.</returns>
    Task<IGenericResult<IReadOnlyList<IEscalationPolicy>>> GetPolicies(
        IFilterExpression? filter,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the escalation policies that are enabled (FDW-4874): the read the alert engine's pass uses. A policy that is not enabled is not read in full.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>List of the enabled escalation policies.</returns>
    Task<IGenericResult<IReadOnlyList<IEscalationPolicy>>> GetEnabledPolicies(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the applicable escalation policy for a workflow.
    /// </summary>
    /// <param name="workflowId">The workflow ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The escalation policy, or null if none applies.</returns>
    Task<IGenericResult<IEscalationPolicy?>> GetPolicyForWorkflow(
        Guid workflowId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the applicable escalation policy for a schedule.
    /// </summary>
    /// <param name="scheduleId">The schedule ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The escalation policy, or null if none applies.</returns>
    Task<IGenericResult<IEscalationPolicy?>> GetPolicyForSchedule(
        Guid scheduleId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a new escalation policy.
    /// </summary>
    /// <param name="policy">The policy to create.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The created escalation policy.</returns>
    Task<IGenericResult<IEscalationPolicy>> CreatePolicy(
        IEscalationPolicy policy,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates an existing escalation policy.
    /// </summary>
    /// <param name="policyId">The policy ID to update.</param>
    /// <param name="policy">The updated policy.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The updated escalation policy.</returns>
    Task<IGenericResult<IEscalationPolicy>> UpdatePolicy(
        Guid policyId,
        IEscalationPolicy policy,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes an escalation policy.
    /// </summary>
    /// <param name="policyId">The policy ID to delete.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A result indicating success or failure.</returns>
    Task<IGenericResult> DeletePolicy(
        Guid policyId,
        CancellationToken cancellationToken = default);
}

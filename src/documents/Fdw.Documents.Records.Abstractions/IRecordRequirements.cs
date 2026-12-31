using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Documents.Records.Abstractions;

/// <summary>Reads and writes the documents an organization's record nodes are expected to have (FDW-3395).</summary>
/// <remarks>A missing row is a failed result with a code, never null. FDW names no table: the application's implementation holds the storage.</remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IRecordRequirements
{
    /// <summary>Lists a node's requirements.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="recordId">The node's public id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The requirements, or a failure coded <c>DocumentRecordNotFound</c> when the organization has none of that id as the node.</returns>
    Task<Result<IReadOnlyList<IRecordRequirement>>> List(Guid organizationId, Guid recordId, CancellationToken cancellationToken = default);

    /// <summary>Lists the organization's requirements in a status, across every node, so a task list or a due list reads them in one call.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="status">The status to list, or null for every status.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The requirements, oldest due first; an empty list when the organization has none.</returns>
    Task<Result<IReadOnlyList<IRecordRequirement>>> ListByStatus(Guid organizationId, string? status, CancellationToken cancellationToken = default);

    /// <summary>Saves a requirement, new or satisfied.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="requirement">The requirement.</param>
    /// <param name="expectedRevision">The organization's revision the caller read (<see cref="IOrganizationRevisions.Current"/>).</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The organization's new revision, or a failure coded <c>DocumentRevisionConflict</c> when its records moved on since <paramref name="expectedRevision"/>, or <c>PublicIdInvalid</c> when the id is not a UUIDv7.</returns>
    Task<Result<long>> Save(Guid organizationId, IRecordRequirement requirement, long expectedRevision, CancellationToken cancellationToken = default);

    /// <summary>Saves a requirement and appends the event that moved it to its history (<see cref="IRequirementHistory"/>) in one unit, so a status move and its history cannot part (FDW-9032).</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="requirement">The requirement as it is after the move.</param>
    /// <param name="step">The event that moved it; it is about <paramref name="requirement"/>.</param>
    /// <param name="expectedRevision">The organization's revision the caller read (<see cref="IOrganizationRevisions.Current"/>).</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The organization's new revision, or a failure coded <c>DocumentRevisionConflict</c> when its records moved on since <paramref name="expectedRevision"/>, or <c>PublicIdInvalid</c> when an id is not a UUIDv7.</returns>
    Task<Result<long>> Move(Guid organizationId, IRecordRequirement requirement, IRequirementEvent step, long expectedRevision, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the organization's requirements that are in any of the statuses named, across all its records, earliest due first (FDW-9032).
    /// Which statuses are open is the application's word, so the caller names them.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="statuses">The statuses to list.</param>
    /// <param name="dueOnOrBefore">The latest due date to list, or null for any.</param>
    /// <param name="skip">The rows to skip.</param>
    /// <param name="take">The rows to take.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The requirements; an empty list when none are in those statuses.</returns>
    Task<Result<IReadOnlyList<IRecordRequirement>>> InStatuses(Guid organizationId, IReadOnlyList<string> statuses, DateOnly? dueOnOrBefore, int skip, int take, CancellationToken cancellationToken = default);
}

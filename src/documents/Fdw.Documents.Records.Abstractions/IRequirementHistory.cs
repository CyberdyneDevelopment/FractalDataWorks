using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Documents.Records.Abstractions;

/// <summary>Reads and records the steps taken on an organization's requirements, oldest first.</summary>
/// <remarks>A missing row is a failed result with a code, never null. FDW names no table: the application's implementation holds the storage.</remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IRequirementHistory
{
    /// <summary>Lists the steps taken on a requirement, oldest first.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="requirementId">The requirement's public id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The steps, or a failure coded <c>DocumentRecordNotFound</c> when the organization has none of that id as the requirement.</returns>
    Task<Result<IReadOnlyList<IRequirementEvent>>> List(Guid organizationId, Guid requirementId, CancellationToken cancellationToken = default);

    /// <summary>Records a step taken on a requirement. A history entry changes no record, so it takes no revision; a status the step moves to is saved with <see cref="IRecordRequirements.Save"/>.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="step">The step.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Success once recorded, or a failure coded <c>PublicIdInvalid</c> when the id is not a UUIDv7.</returns>
    Task<Result> Record(Guid organizationId, IRequirementEvent step, CancellationToken cancellationToken = default);
}

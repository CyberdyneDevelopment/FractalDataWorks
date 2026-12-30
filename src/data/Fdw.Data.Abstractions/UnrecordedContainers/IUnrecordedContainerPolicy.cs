using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Data.Abstractions;

/// <summary>
/// Says whether a pipeline run may use a table that is not a recorded container of its data store (FDW-7988), as the setting
/// <see cref="UnrecordedContainerOption.UnrecordedContainersInRuns"/> stands for a tenant.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IUnrecordedContainerPolicy
{
    /// <summary>Gets whether a run of a tenant may use a table that is not recorded.</summary>
    /// <param name="tenantId">The tenant the run acts in; null reads the server's value alone.</param>
    /// <param name="cancellationToken">Cancels the read of the setting; a cancel is passed up as a cancel.</param>
    /// <returns>
    /// The answer. A failure when the settings cannot be read, state a value that is neither choice, or nothing states or declares one: the declared value
    /// never stands in for a read that failed.
    /// </returns>
    Task<Result<bool>> Allows(Guid? tenantId, CancellationToken cancellationToken = default);
}

using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Pipelines.Abstractions.Rights;

/// <summary>Takes the stored rights off a schedule or webhook.</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IRunRightsRemoval
{
    /// <summary>Revokes the grant, removes the run roles and switches the holder off.</summary>
    /// <param name="holderKind">The kind of holder.</param>
    /// <param name="holderId">The holder.</param>
    /// <param name="cancellationToken">Cancels the removal.</param>
    /// <returns>Success, not found, or why the caller may not.</returns>
    Task<Result> Remove(string holderKind, Guid holderId, CancellationToken cancellationToken = default);
}

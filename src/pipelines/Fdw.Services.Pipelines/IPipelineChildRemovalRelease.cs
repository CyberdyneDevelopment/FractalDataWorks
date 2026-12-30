using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;

namespace Fdw.Services.Pipelines;

/// <summary>
/// Closes what refers to one kind of a pipeline's children when a write leaves the pipeline without some of them (FDW-8120). The package that owns the child's
/// configuration type gives it; the pipeline domain provider calls it in the write's unit.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IPipelineChildRemovalRelease
{
    /// <summary>Gets the configuration type of the children whose references this closes.</summary>
    Type ChildType { get; }

    /// <summary>Closes, in <paramref name="unit"/>, what refers to the removed children.</summary>
    /// <param name="childIds">The durable Ids of the removed children.</param>
    /// <param name="unit">The unit of the write that removes them.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success; otherwise the failure that stops the write.</returns>
    Task<Result> Release(IReadOnlyCollection<Guid> childIds, ConfigurationWriteScope unit, CancellationToken cancellationToken = default);
}

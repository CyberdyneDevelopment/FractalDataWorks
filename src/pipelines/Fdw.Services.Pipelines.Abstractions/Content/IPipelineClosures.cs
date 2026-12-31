using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Pipelines.Abstractions.Content;

/// <summary>Reads the closure of a pipeline.</summary>
public interface IPipelineClosures
{
    /// <summary>Gets the closure of a pipeline, reading what it starts in the caller's view.</summary>
    /// <param name="pipeline">The pipeline, read whole.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The closure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<PipelineClosure>> Of(IPipelineImplementationConfiguration pipeline, CancellationToken cancellationToken = default);

    /// <summary>Gets the closure of a stored pipeline, reading it and what it starts in the caller's view.</summary>
    /// <param name="pipelineId">The pipeline.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The closure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<PipelineClosure>> Of(Guid pipelineId, CancellationToken cancellationToken = default);
}

using Fdw.Results;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Runs;

/// <summary>
/// The one check that a pipeline about to be started is not abstract (FDW-8724): planned, with what it reads and writes stated and no steps built.
/// </summary>
/// <remarks>
/// Asked by <see cref="PipelineRuns"/> at every start, and by a host's trigger in its judgment, before it records a run, so a start refused for what the caller
/// asked for leaves no run, no metrics row and no error line (FDW-6520). It is the pipeline's type that says whether a pipeline is abstract.
/// </remarks>
public static class AbstractPipelineStart
{
    /// <summary>Judges a pipeline that is about to be started.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="pipeline">The pipeline, read whole: a read of the record alone holds none of what its type judges.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The refusal, <c>PIPELINERUNS-20833</c>, when the pipeline is abstract; null when it is not, or its type is one no option names, which the start's own lookup refuses.</returns>
    public static Result? Refusal<TOwner>(IPipelineImplementationConfiguration pipeline, ILogger<TOwner> logger)
    {
        var type = PipelineTypes.ByName(pipeline.Implementation);
        if (ReferenceEquals(type, PipelineTypes.NotFound) || !type.IsAbstract(pipeline))
            return null;

        return Failure.From(PipelineRunsLog<TOwner>.PipelineIsAbstract(logger, pipeline.Name));
    }
}

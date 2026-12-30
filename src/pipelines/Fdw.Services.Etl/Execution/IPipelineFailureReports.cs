using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Buffering;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Reports a pipeline's run, when it has ended, to the evaluations attached to the pipeline (FDW-3864, FDW-9639): the report reads what the run's end wrote and
/// answers its caller nothing, so it is <see cref="BufferedAttribute"/>. The run queues it on the generated <c>BufferedPipelineFailureReports</c>, a writer of the
/// run (<see cref="BufferScopes.Run"/>), only after its own records are written (the run's records writer is drained, its Complete written), and drains it before
/// its scope ends.
/// </summary>
[Buffered]
internal interface IPipelineFailureReports
{
    /// <summary>Reports the pipeline's run once; what the report could not judge is logged by <see cref="PipelineFailureReporter"/>.</summary>
    /// <param name="pipelineId">The Id of the pipeline whose run ended.</param>
    /// <param name="pipelineName">The pipeline whose run ended.</param>
    /// <param name="executionId">The run that ended.</param>
    /// <param name="tenantId">The tenant the run belongs to.</param>
    /// <param name="scheduleName">The schedule whose fire started the run; none for a run no schedule started.</param>
    /// <param name="cancellationToken">Ends the caller's wait for room in the queue.</param>
    /// <returns>A task that completes when the report is queued.</returns>
    Task Report(Guid pipelineId, string pipelineName, Guid executionId, Guid? tenantId, string? scheduleName, CancellationToken cancellationToken = default);
}

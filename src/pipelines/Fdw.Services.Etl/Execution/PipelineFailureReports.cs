using System;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Etl.Execution;

/// <summary>The inner writer of a run's failure report (FDW-9639): <see cref="PipelineFailureReporter"/> in the run's DI scope.</summary>
internal sealed class PipelineFailureReports : IPipelineFailureReports
{
    private readonly PipelineFailureReporter _reporter;

    /// <summary>Initializes a new instance of the <see cref="PipelineFailureReports"/> class.</summary>
    /// <param name="reporter">Judges the run against the pipeline's evaluations.</param>
    internal PipelineFailureReports(PipelineFailureReporter reporter)
    {
        _reporter = reporter;
    }

    /// <inheritdoc />
    /// <remarks>Why the answer is not kept: the report observes the run, and every way it can fail is logged with its own line by the reporter.</remarks>
    public async Task Report(Guid pipelineId, string pipelineName, Guid executionId, Guid? tenantId, string? scheduleName, CancellationToken cancellationToken = default)
        => _ = await _reporter.Report(pipelineId, pipelineName, executionId, tenantId, scheduleName, cancellationToken).ConfigureAwait(false);
}

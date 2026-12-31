using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Etl.Execution;

/// <summary>Reads how a pipeline's finished runs ended, newest first, for the failure rule (FDW-3864).</summary>
public interface IPipelineRunHistory
{
    /// <summary>Reads one page of the pipeline's runs that succeeded, failed or timed out, in one tenant.</summary>
    /// <param name="tenantId">The tenant whose runs are read.</param>
    /// <param name="pipelineName">The pipeline.</param>
    /// <param name="skip">How many of the newest runs to skip.</param>
    /// <param name="take">How many runs to read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The runs, newest first; empty only when there are no more.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<IReadOnlyList<PipelineRunOutcome>>> Page(Guid tenantId, string pipelineName, int skip, int take, CancellationToken cancellationToken = default);
}

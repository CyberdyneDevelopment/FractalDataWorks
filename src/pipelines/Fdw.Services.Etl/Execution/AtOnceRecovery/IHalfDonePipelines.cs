using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Etl.Execution.AtOnceRecovery;

/// <summary>Reads the half-done rule a pipeline states (FDW-6986).</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
internal interface IHalfDonePipelines
{
    /// <summary>Reads a pipeline's half-done rule.</summary>
    /// <param name="tenantId">The tenant the run belongs to.</param>
    /// <param name="pipelineId">The Id of the pipeline.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The pipeline with its rule, or a null value when no pipeline has the Id; a failure when it cannot be read.</returns>
    Task<Result<HalfDonePipeline?>> RuleOf(Guid tenantId, Guid pipelineId, CancellationToken cancellationToken = default);
}

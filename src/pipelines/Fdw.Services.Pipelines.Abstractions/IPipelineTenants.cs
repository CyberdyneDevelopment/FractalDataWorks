using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Pipelines.Abstractions;

/// <summary>
/// Says which tenant a pipeline belongs to (FDW-8428). A pipeline's configuration does not carry it: the tenant is an ambient column of the pipeline's row.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IPipelineTenants
{
    /// <summary>Reads the tenant a pipeline belongs to, through the caller's own view of the store.</summary>
    /// <param name="pipelineId">The pipeline's durable id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The tenant; a failure when the read fails, when the caller's view holds no current row of that pipeline, or when the row states no tenant.</returns>
    Task<Result<Guid>> Of(Guid pipelineId, CancellationToken cancellationToken = default);
}

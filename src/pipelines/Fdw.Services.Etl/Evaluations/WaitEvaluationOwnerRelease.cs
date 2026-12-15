using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Evaluations;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Pipelines;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>
/// Retires the level of evaluations on waiting runs an owner states when the owner is deleted (FDW-3161, FDW-3975), so no level is left naming a pipeline or a schedule that
/// is gone.
/// </summary>
public sealed class WaitEvaluationOwnerRelease
{
    private readonly IConfigurationGatewayProvider _gateways;
    private readonly ILogger _logger;
    private readonly WaitEvaluationRows _rows;

    /// <summary>Initializes a new instance of the <see cref="WaitEvaluationOwnerRelease"/> class.</summary>
    /// <param name="gateways">Reaches the configuration containers.</param>
    /// <param name="logger">The logger.</param>
    public WaitEvaluationOwnerRelease(IConfigurationGatewayProvider gateways, ILogger? logger = null)
    {
        _gateways = gateways;
        _logger = logger ?? NullLogger.Instance;
        _rows = new WaitEvaluationRows(_logger);
    }

    /// <summary>Retires the level of a pipeline that is deleted.</summary>
    /// <param name="name">The pipeline's name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the failure that left the level in place.</returns>
    public Task<IGenericResult> ReleasePipeline(string name, CancellationToken cancellationToken = default) =>
        Release(WaitEvaluationOwners.Pipeline, name, cancellationToken);

    /// <summary>Retires the level of a schedule that is deleted.</summary>
    /// <param name="name">The schedule's name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the failure that left the level in place.</returns>
    public Task<IGenericResult> ReleaseSchedule(string name, CancellationToken cancellationToken = default) =>
        Release(WaitEvaluationOwners.Schedule, name, cancellationToken);

    private async Task<IGenericResult> Release(string kind, string name, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(name))
            return GenericResult.Failure(WaitEvaluationLog.OwnerNameRequired(_logger, kind));

        var gateway = _gateways.Get(PipelineTypes.ConfigurationConnection);
        if (gateway.IsFailure || gateway.Value is null)
        {
            return gateway;
        }

        var levels = await _rows.Levels(gateway.Value, cancellationToken).ConfigureAwait(false);
        if (levels.IsFailure || levels.Value is null)
        {
            return levels;
        }

        var owned = levels.Value.Where(row => WaitEvaluationRows.Owns(kind, name, row.OwnerKind, row.OwnerName)).Select(row => row.Id).ToList();
        var retired = await WaitEvaluationRows.Retire(gateway.Value, WaitEvaluationRows.LevelContainer, owned, cancellationToken).ConfigureAwait(false);
        return retired.IsFailure ? GenericResult.Failure(WaitEvaluationLog.NotReleased(_logger, string.Concat(kind, ":", name), retired.CurrentMessage)) : retired;
    }
}

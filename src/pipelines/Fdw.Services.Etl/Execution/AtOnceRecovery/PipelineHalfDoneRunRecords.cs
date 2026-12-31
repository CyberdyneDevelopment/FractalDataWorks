using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Extensions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Pipelines;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Etl.Execution.AtOnceRecovery;

/// <summary>
/// Reads and closes the records of a run whose claim lapsed (FDW-6986): the run's row in <c>etl.PipelineExecution</c> and its execution items. A run's end is written once: a run already closed is
/// never written again, so the reason a run ended with stays whichever of the sweep and the run's own end comes last.
/// </summary>
internal sealed class PipelineHalfDoneRunRecords : IHalfDoneRunRecords
{
    private const string PathName = "etl";
    private const string ContainerName = "PipelineExecution";
    private const string ResultCode = "PipelineRunEndedHalfDone";

    private readonly IServiceScopeFactory _scopes;
    private readonly IHostPipelineRuns _pipelineRuns;
    private readonly ILogger<PipelineHalfDoneRunRecords> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineHalfDoneRunRecords"/> class.</summary>
    /// <param name="scopes">Gives each call a scope of its own, as the request store does.</param>
    /// <param name="pipelineRuns">The host's pipeline runs, which name the operational store.</param>
    /// <param name="logger">The logger.</param>
    public PipelineHalfDoneRunRecords(IServiceScopeFactory scopes, IHostPipelineRuns pipelineRuns, ILogger<PipelineHalfDoneRunRecords>? logger = null)
    {
        _scopes = scopes;
        _pipelineRuns = pipelineRuns;
        _logger = logger ?? NullLogger<PipelineHalfDoneRunRecords>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<HalfDoneRunRow?>> Read(Guid tenantId, Guid executionId, CancellationToken cancellationToken = default)
    {
        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            Elevate(scope.ServiceProvider, tenantId);
            if (_pipelineRuns.OperationalConnection is not { Length: > 0 } store)
                return Failure.From(PipelineRunRecoveryLog<PipelineHalfDoneRunRecords>.StoreNotNamed(_logger));

            var gateway = scope.ServiceProvider.GetRequiredService<IDataGatewayProvider>().ByName(DataGatewayNames.HostServices);
            var rows = await gateway.Execute<IEnumerable<EtlPipelineExecutionRecord>>(
                Query.From<EtlPipelineExecutionRecord>(store, PathName, ContainerName).Where("Id", executionId).Build(), cancellationToken).ConfigureAwait(false);
            if (!rows.HasSucceeded(out var rowsValue) || rowsValue is null)
                return rows.PassUp<HalfDoneRunRow?>();

            if (rowsValue.FirstOrDefault() is not { } row)
                return Result<HalfDoneRunRow?>.NoValue();

            var item = await scope.ServiceProvider.GetRequiredService<IExecutionTracker>().GetItem(executionId, cancellationToken).ConfigureAwait(false);
            return !item.HasSucceeded(out var itemValue) || itemValue is null
                ? item.PassUp<HalfDoneRunRow?>()
                : Result<HalfDoneRunRow?>.Succeeded(new HalfDoneRunRow(row.Id, row.PipelineName, itemValue.SubjectId, row.RunMode, !itemValue.State.IsTerminal));
        }
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Close(Guid tenantId, Guid executionId, string reason, CancellationToken cancellationToken = default)
    {
        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            Elevate(scope.ServiceProvider, tenantId);
            if (_pipelineRuns.OperationalConnection is not { Length: > 0 } store)
                return Failure.From(PipelineRunRecoveryLog<PipelineHalfDoneRunRecords>.StoreNotNamed(_logger));

            var tracker = scope.ServiceProvider.GetRequiredService<IExecutionTracker>();
            var current = await tracker.GetItem(executionId, cancellationToken).ConfigureAwait(false);
            if (!current.HasSucceeded(out var currentValue))
                return current.PassUp();

            if (currentValue is null)
                return Failure.From(PipelineAtOnceRecoveryLog<PipelineHalfDoneRunRecords>.RunRecordNotReadable(_logger, executionId, "the run has no execution item"));

            // Why nothing is written for a run that is already closed: the run's own end may have come first, and its state and reason stand.
            if (currentValue.State.IsTerminal)
                return Result.Succeeded();

            // A run that was told to stop ends with that stop (FDW-10521).
            var read = await PipelineRunStopRecord.Read(tracker, executionId, _logger, cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var stop))
                return read.PassUp();

            var (state, code, message) = stop is not null
                ? (stop.Outcome.ClosesIn, stop.Outcome.Name, stop.Reason)
                : (ExecutionStateTypes.Interrupted, ResultCode, reason);
            var gateway = scope.ServiceProvider.GetRequiredService<IDataGatewayProvider>().ByName(DataGatewayNames.HostServices);
            var updated = await gateway.Execute<int>(
                Update.In<ExecutionUpdateRecord>(ContainerName).DataStore(store).Path(PathName).Where("Id", executionId)
                    .Value(new ExecutionUpdateRecord { Status = state.Name, CompletedAt = DateTimeOffset.UtcNow, ErrorMessage = message }),
                cancellationToken).ConfigureAwait(false);
            if (!updated.HasSucceeded(out _))
                return updated.PassUp();

            return await OpenRunRecords.Of(scope.ServiceProvider, store, _logger).Close(executionId, state, code, message, cancellationToken).ConfigureAwait(false);
        }
    }

    private static void Elevate(IServiceProvider services, Guid tenantId)
    {
        var accessor = services.GetRequiredService<IAuthenticationContextAccessor>();
        if (accessor.Current is null)
        {
            accessor.Current = new SystemAuthenticationContext(tenantId);
        }
    }
}

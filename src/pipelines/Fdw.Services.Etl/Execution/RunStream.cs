using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Extensions;
using Fdw.Data;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Logging;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Etl.Pipelines.Loads;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Hubs;
using Fdw.Services.Pipelines.Notifications;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// The pieces a run gives its person (FDW-6140), the rows of <c>etl.PipelineRunStream</c> in the operational store. The row id is the sequence, so a read after a sequence is one range read in order, and a restart
/// writes under the chain's first run so its pieces follow the first run's. A read takes any run of the chain and finds the first through the execution tracker (FDW-8038). Only the person the piece is addressed
/// to reads it, or whoever the host's <see cref="IRunAudience"/> names.
/// </summary>
/// <remarks>
/// A run that acts as no person writes nothing: there is nobody to follow it. Pieces older than the setting <c>RunStreamRetentionSeconds</c> are removed as the next step starts, so the table does not grow without
/// a sweeper of its own; the setting and <c>RunStreamPageSize</c> are required, and a host that sets neither neither writes nor reads.
/// </remarks>
public sealed class RunStream : IRunStream
{
    private const string PathName = "etl";
    private const string ContainerName = "PipelineRunStream";

    private readonly IDataGatewayProvider _gateways;
    private readonly IEffectiveSettingsProvider _settings;
    private readonly IReadOnlyList<IRunAudience> _audiences;
    private readonly TimeProvider _time;
    private readonly IExecutionTracker _tracker;
    private readonly IPipelineStatusBroadcaster? _broadcaster;
    private readonly IHostPipelineRuns _pipelineRuns;
    private readonly RunTenantReach _reach;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="RunStream"/> class.</summary>
    /// <param name="gateways">Gives the data gateway the operational store is reached through.</param>
    /// <param name="settings">Reads the retention and the page size.</param>
    /// <param name="audiences">The audiences the host registered; none lets the person alone follow.</param>
    /// <param name="time">The clock a piece is stamped with.</param>
    /// <param name="tracker">Reads a run's execution item, which states the run it restarts.</param>
    /// <param name="pipelineRuns">The host's pipeline runs, which name the operational store.</param>
    /// <param name="reach">Checks the caller's tenant before a read or a write.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="broadcaster">Pushes each piece written to the hub group of its person, through the relay on a host that serves no hub (FDW-6140); a host with none keeps the pieces and the person reads them from the stream.</param>
    public RunStream(
        IDataGatewayProvider gateways, IEffectiveSettingsProvider settings, IEnumerable<IRunAudience> audiences, TimeProvider time, IExecutionTracker tracker, IHostPipelineRuns pipelineRuns, RunTenantReach reach,
        ILogger<RunStream>? logger = null,
        IPipelineStatusBroadcaster? broadcaster = null)
    {
        _broadcaster = broadcaster;
        _gateways = gateways;
        _settings = settings;
        _audiences = [.. audiences];
        _time = time;
        _tracker = tracker;
        _pipelineRuns = pipelineRuns;
        _reach = reach;
        _logger = logger ?? NullLogger<RunStream>.Instance;
    }

    // How long a piece is kept: what the run read once when it started and carries on its identity (FDW-9639), or, for an identity made outside a graph run, which
    // carries none, the setting read for this piece.
    private async Task<IGenericResult<int>> RetentionOf(FlowRunIdentity identity, CancellationToken cancellationToken)
    {
        if (identity.StreamRetention is { } carried)
        {
            return GenericResult<int>.Success((int)carried.TotalSeconds);
        }

        var kept = await _settings.Read<int>(SettingDefinitions.RunStreamRetentionSeconds, identity.TenantId, null, cancellationToken).ConfigureAwait(false);
        if (kept.IsFailure || kept.Value is not { } keptStated)
        {
            return kept.ToNewResult<int>();
        }

        return keptStated.TryGetValue(out var retention) && retention > 0
            ? GenericResult<int>.Success(retention)
            : GenericResult<int>.Failure(RunStreamLog.SettingNotSet(_logger, SettingDefinitions.RunStreamRetentionSeconds, "written"));
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Write(FlowRunIdentity identity, string kind, string? step, string? text, CancellationToken cancellationToken = default)
    {
        if (identity.PersonId is not { } person)
        {
            return GenericResult.Success();
        }

        var store = _pipelineRuns.OperationalConnection;
        if (string.IsNullOrWhiteSpace(store))
        {
            return GenericResult.Failure(RunStreamLog.NoStore(_logger));
        }

        var reached = await _reach.ToChange(identity.TenantId, "the write of a run's stream", cancellationToken).ConfigureAwait(false);
        if (reached.IsFailure)
        {
            return reached;
        }

        var kept = await RetentionOf(identity, cancellationToken).ConfigureAwait(false);
        if (kept.IsFailure)
        {
            return kept;
        }

        var retention = kept.Value;

        var gateway = _gateways.ByName(DataGatewayNames.HostServices);
        var now = _time.GetUtcNow();
        if (string.Equals(kind, RunStreamKinds.StepStarted, StringComparison.Ordinal))
        {
            // Only the run's tenant: the retention is that tenant's setting.
            // Why swept as a step starts: a step is not a hot path, and the table needs no sweeper of its own to stay within what the setting keeps.
            var swept = await gateway.Execute<int>(
                Delete.From(ContainerName).DataStore(store).Path(PathName)
                    .Where("TenantId", identity.TenantId).Where("CreatedAt", FilterOperators.ByName("LessThan"), now.AddSeconds(-retention)).Build(), cancellationToken).ConfigureAwait(false);
            if (swept.IsFailure)
            {
                return GenericResult.Failure(RunStreamLog.NotWritten(_logger, kind, identity.ExecutionId, LoadFailureText.Of(swept)));
            }
        }

        var pieceId = Guid.CreateVersion7();
        var inserted = await gateway.Execute<int>(
            Insert.Into<EtlPipelineRunStreamRecord>(ContainerName).DataStore(store).Path(PathName).Value(new EtlPipelineRunStreamRecord
            {
                PieceId = pieceId,
                TenantId = identity.TenantId,
                ClaimRootId = identity.ClaimRootId,
                ExecutionId = identity.ExecutionId,
                PersonId = person,
                Kind = kind,
                StepName = step,
                Text = text,
                CreatedAt = now,
            }),
            cancellationToken).ConfigureAwait(false);
        if (inserted.IsFailure)
        {
            return GenericResult.Failure(RunStreamLog.NotWritten(_logger, kind, identity.ExecutionId, LoadFailureText.Of(inserted)));
        }

        await Push(gateway, store, pieceId, identity, person, (kind, step, text), now, cancellationToken).ConfigureAwait(false);
        return GenericResult.Success();
    }

    // The piece is kept; telling the person is best effort and never fails the step: what is not pushed is read from the stream after the last sequence the person holds. The sequence is the one
    // the table gave the row, read back by the piece's own id.
    private async Task Push(
        IDataGateway gateway, string store, Guid pieceId, FlowRunIdentity identity, Guid person, (string Kind, string? Step, string? Text) piece, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (_broadcaster is not { } broadcaster)
        {
            return;
        }

        var read = await gateway.Execute<IEnumerable<EtlPipelineRunStreamRecord>>(
            Query.From<EtlPipelineRunStreamRecord>(store, PathName, ContainerName).Where(r => r.PieceId).Equal(pieceId).Build(), cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value?.FirstOrDefault() is not { } kept)
        {
            _ = RunStreamLog.NotPushed(_logger, pieceId, identity.ExecutionId, read.IsFailure ? LoadFailureText.Of(read) : "the piece just written was not found");
            return;
        }

        await broadcaster.BroadcastRunPiece(new PipelineRunPieceUpdate
        {
            ClaimRootId = identity.ClaimRootId,
            PersonId = person,
            Sequence = kept.RowId,
            ExecutionId = identity.ExecutionId,
            Kind = piece.Kind,
            StepName = piece.Step,
            Text = piece.Text,
            CreatedAt = now,
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<RunStreamPiece>>> ReadAfter(
        Guid tenantId, Guid person, Guid executionId, long afterSequence, int? take, CancellationToken cancellationToken = default)
    {
        var store = _pipelineRuns.OperationalConnection;
        if (string.IsNullOrWhiteSpace(store))
        {
            return GenericResult<IReadOnlyList<RunStreamPiece>>.Failure(RunStreamLog.NoStore(_logger));
        }

        var reached = await _reach.ToRead(tenantId, "the read of a run's stream", cancellationToken).ConfigureAwait(false);
        if (reached.IsFailure)
        {
            return reached.ToNewResult<IReadOnlyList<RunStreamPiece>>();
        }

        var sized = await PageSize(tenantId, take, cancellationToken).ConfigureAwait(false);
        if (sized.IsFailure)
        {
            return sized.ToNewResult<IReadOnlyList<RunStreamPiece>>();
        }

        var first = await FirstOfChain(tenantId, executionId, cancellationToken).ConfigureAwait(false);
        if (first.IsFailure)
        {
            return first.ToNewResult<IReadOnlyList<RunStreamPiece>>();
        }

        var claimRootId = first.Value;
        var read = await _gateways.ByName(DataGatewayNames.HostServices).Execute<IEnumerable<EtlPipelineRunStreamRecord>>(
            Query.From<EtlPipelineRunStreamRecord>(store, PathName, ContainerName)
                .Where(r => r.TenantId).Equal(tenantId)
                .Where(r => r.ClaimRootId).Equal(claimRootId)
                .Where(r => r.RowId).GreaterThan(afterSequence)
                .OrderBy(r => r.RowId)
                .Paging(0, sized.Value)
                .Build(),
            cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is null)
        {
            return GenericResult<IReadOnlyList<RunStreamPiece>>.Failure(RunStreamLog.NotRead(_logger, claimRootId, LoadFailureText.Of(read)));
        }

        var rows = read.Value.ToList();
        if (rows.Count > 0 && rows.Any(row => row.PersonId != person))
        {
            var allowed = await MayFollow(person, tenantId, claimRootId, cancellationToken).ConfigureAwait(false);
            if (!allowed)
            {
                return GenericResult<IReadOnlyList<RunStreamPiece>>.Failure(RunStreamLog.NotYours(_logger, person, claimRootId));
            }
        }

        return GenericResult<IReadOnlyList<RunStreamPiece>>.Success(
            [.. rows.Select(row => new RunStreamPiece(row.RowId, row.ExecutionId, row.Kind, row.StepName, row.Text, row.CreatedAt))]);
    }

    // How many pieces one read gives: the tenant's page size, or fewer when the caller asks for fewer.
    private async Task<IGenericResult<int>> PageSize(Guid tenantId, int? take, CancellationToken cancellationToken)
    {
        var sized = await _settings.Read<int>(SettingDefinitions.RunStreamPageSize, tenantId, null, cancellationToken).ConfigureAwait(false);
        if (sized.IsFailure || sized.Value is not { } stated)
        {
            return sized.ToNewResult<int>();
        }

        if (!stated.TryGetValue(out var page) || page <= 0)
        {
            return GenericResult<int>.Failure(RunStreamLog.SettingNotSet(_logger, SettingDefinitions.RunStreamPageSize, "read"));
        }

        return GenericResult<int>.Success(take is { } asked && asked > 0 && asked < page ? asked : page);
    }

    // Each restart's execution item states the run it restarts, so the walk goes back until an item states none. A run of another tenant answers the not-found of an unknown one, also to a caller whose tracker
    // reaches every tenant, because the pieces are read in the caller's tenant.
    private async Task<IGenericResult<Guid>> FirstOfChain(Guid tenantId, Guid executionId, CancellationToken cancellationToken)
    {
        var walked = new HashSet<Guid>();
        var current = executionId;
        while (walked.Add(current))
        {
            var read = await _tracker.GetItem(current, cancellationToken).ConfigureAwait(false);
            if (read.IsFailure || read.Value is not { } item)
            {
                return read.ToNewResult<Guid>();
            }

            if (item.TenantId != tenantId)
            {
                return GenericResult<Guid>.Failure(OperationsLog.ExecutionItemNotFound(_logger, current));
            }

            if (!item.Parameters.TryGetValue(PipelineRunRequestStore.ContinuesRunParameter, out var stated))
            {
                return GenericResult<Guid>.Success(current);
            }

            if (!Guid.TryParse(Convert.ToString(stated, CultureInfo.InvariantCulture), out var before))
            {
                return GenericResult<Guid>.Failure(RunStreamLog.ChainNotFollowed(_logger, executionId, $"run {current} states a run it restarts that is not an id"));
            }

            current = before;
        }

        return GenericResult<Guid>.Failure(RunStreamLog.ChainNotFollowed(_logger, executionId, $"run {current} is restarted from itself"));
    }

    // An audience that cannot answer is not a yes: a person is followed only when one says so.
    private async Task<bool> MayFollow(Guid person, Guid tenantId, Guid claimRootId, CancellationToken cancellationToken)
    {
        foreach (var audience in _audiences)
        {
            var answer = await audience.MayFollow(person, tenantId, claimRootId, cancellationToken).ConfigureAwait(false);
            if (answer.IsSuccess && answer.Value)
            {
                return true;
            }
        }

        return false;
    }
}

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
/// A run that acts as no person writes nothing: there is nobody to follow it. Pieces older than the setting <c>RunStreamRetentionSeconds</c> are removed as a step starts, at most once a minute for a tenant on a host, so the table does not grow without
/// a sweeper of its own; the setting and <c>RunStreamPageSize</c> are required, and a host that sets neither neither writes nor reads.
/// </remarks>
public sealed class RunStream : IRunStream
{
    private const string PathName = "etl";
    private const string ContainerName = "PipelineRunStream";

    // Whether only the person a piece is addressed to is given it.
    private const string ForPersonAloneColumn = "ForPersonAlone";

    private readonly IDataGatewayProvider _gateways;
    private readonly IEffectiveSettingsProvider _settings;
    private readonly IReadOnlyList<IRunAudience> _audiences;
    private readonly TimeProvider _time;
    private readonly IExecutionTracker _tracker;
    private readonly IPipelineStatusBroadcaster? _broadcaster;
    private readonly IHostPipelineRuns _pipelineRuns;
    private readonly RunTenantReach _reach;
    private readonly RunStreamSweeps? _sweeps;
    private readonly ILogger<RunStream> _logger;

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
    /// <param name="sweeps">Limits how often this host removes a tenant's old pieces; without it they are removed as each step starts.</param>
    public RunStream(
        IDataGatewayProvider gateways, IEffectiveSettingsProvider settings, IEnumerable<IRunAudience> audiences, TimeProvider time, IExecutionTracker tracker, IHostPipelineRuns pipelineRuns, RunTenantReach reach,
        ILogger<RunStream>? logger = null,
        IPipelineStatusBroadcaster? broadcaster = null,
        RunStreamSweeps? sweeps = null)
    {
        _sweeps = sweeps;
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<int>> RetentionOf(FlowRunIdentity identity, CancellationToken cancellationToken)
    {
        if (identity.StreamRetention is { } carried)
        {
            return Result<int>.Succeeded((int)carried.TotalSeconds);
        }

        var kept = await _settings.Read<int>(SettingDefinitions.RunStreamRetentionSeconds, identity.TenantId, null, cancellationToken).ConfigureAwait(false);
        if (!kept.HasSucceeded(out var keptValue))
        {
            return kept.PassUp<int>();
        }

        return keptValue is { } keptStated && keptStated.TryGetValue(out var retention) && retention > 0
            ? Result<int>.Succeeded(retention)
            : Failure.From(RunStreamLog<RunStream>.SettingNotSet(_logger, SettingDefinitions.RunStreamRetentionSeconds, "written"));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Write(FlowRunIdentity identity, string kind, string? step, string? text, CancellationToken cancellationToken = default) =>
        Keep(new RunPieceToWrite(identity, kind, step, text), cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> WriteForPersonAlone(FlowRunIdentity identity, string kind, string? step, string? text, CancellationToken cancellationToken = default) =>
        Keep(new RunPieceToWrite(identity, kind, step, text, ForPersonAlone: true), cancellationToken);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Keep(RunPieceToWrite toWrite, CancellationToken cancellationToken)
    {
        var (identity, kind, step, text, forPersonAlone) = toWrite;
        if (identity.PersonId is not { } person)
        {
            return Result.Succeeded();
        }

        var store = _pipelineRuns.OperationalConnection;
        if (string.IsNullOrWhiteSpace(store))
        {
            return Failure.From(RunStreamLog<RunStream>.NoStore(_logger));
        }

        var reached = await _reach.ToChange(identity.TenantId, "the write of a run's stream", cancellationToken).ConfigureAwait(false);
        if (!reached.IsSuccess)
        {
            return reached;
        }

        var retained = await RetentionOf(identity, cancellationToken).ConfigureAwait(false);
        if (!retained.HasSucceeded(out var retention))
        {
            return retained.PassUp();
        }

        var gateway = _gateways.ByName(DataGatewayNames.HostServices);
        var now = _time.GetUtcNow();
        if (string.Equals(kind, RunStreamKinds.StepStarted, StringComparison.Ordinal) && _sweeps?.TryTake(identity.TenantId) != false)
        {
            // Only the run's tenant: the retention is that tenant's setting.
            // Why swept as a step starts: a step is not a hot path, and the table needs no sweeper of its own to stay within what the setting keeps.
            var swept = await gateway.Execute<int>(
                Delete.From(ContainerName).DataStore(store).Path(PathName)
                    .Where("TenantId", identity.TenantId).Where("CreatedAt", FilterOperators.ByName("LessThan"), now.AddSeconds(-retention)).Build(), cancellationToken).ConfigureAwait(false);
            if (swept.IsCancelled)
            {
                _sweeps?.GiveBack(identity.TenantId);
                return swept.WithoutValue();
            }

            if (swept.IsFailure)
            {
                _sweeps?.GiveBack(identity.TenantId);
                return Failure.From(RunStreamLog<RunStream>.NotWritten(_logger, kind, identity.ExecutionId, LoadFailureText.Of(swept.WithoutValue())));
            }
        }

        var piece = new EtlPipelineRunStreamRecord
        {
            PieceId = Guid.CreateVersion7(),
            TenantId = identity.TenantId,
            ClaimRootId = identity.ClaimRootId,
            ExecutionId = identity.ExecutionId,
            PersonId = person,
            Kind = kind,
            StepName = step,
            Text = text,
            CreatedAt = now,
        };
        return await Stored(gateway, store, piece, forPersonAlone, cancellationToken).ConfigureAwait(false);
    }

    // The piece in the store and, when the host pushes pieces, on its way to who follows the run.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Stored(IDataGateway gateway, string store, EtlPipelineRunStreamRecord piece, bool forPersonAlone, CancellationToken cancellationToken)
    {
        if (_broadcaster is not { } broadcaster)
        {
            var kept = await gateway.Execute<int>(Inserting(store, piece, forPersonAlone, []), cancellationToken).ConfigureAwait(false);
            if (kept.IsCancelled)
            {
                return kept.WithoutValue();
            }

            return kept.IsFailure ? NotWritten(kept.WithoutValue(), piece) : Result.Succeeded();
        }

        var inserted = await gateway.Execute<IReadOnlyList<IReadOnlyDictionary<string, object?>>>(
            Inserting(store, piece, forPersonAlone, [nameof(EtlPipelineRunStreamRecord.RowId)]), cancellationToken).ConfigureAwait(false);
        if (inserted.IsCancelled)
        {
            return inserted.WithoutValue();
        }

        if (!inserted.HasSucceeded(out var returned))
        {
            return NotWritten(inserted.WithoutValue(), piece);
        }

        await Push(broadcaster, piece, forPersonAlone, returned, cancellationToken).ConfigureAwait(false);
        return Result.Succeeded();
    }

    // The insert of a piece. The column that keeps a piece for the person alone is written only for such a piece, so a store whose table does not have the column yet keeps every other piece.
    private static DataGatewayCall Inserting(string store, EtlPipelineRunStreamRecord piece, bool forPersonAlone, string[] returned)
    {
        if (!forPersonAlone)
        {
            var insert = Insert.Into<EtlPipelineRunStreamRecord>(ContainerName).DataStore(store).Path(PathName);
            return (returned.Length > 0 ? insert.Returning(returned) : insert).Value(piece);
        }

        var values = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [nameof(EtlPipelineRunStreamRecord.PieceId)] = piece.PieceId,
            [nameof(EtlPipelineRunStreamRecord.TenantId)] = piece.TenantId,
            [nameof(EtlPipelineRunStreamRecord.ClaimRootId)] = piece.ClaimRootId,
            [nameof(EtlPipelineRunStreamRecord.ExecutionId)] = piece.ExecutionId,
            [nameof(EtlPipelineRunStreamRecord.PersonId)] = piece.PersonId,
            [nameof(EtlPipelineRunStreamRecord.Kind)] = piece.Kind,
            [nameof(EtlPipelineRunStreamRecord.StepName)] = piece.StepName,
            [nameof(EtlPipelineRunStreamRecord.Text)] = piece.Text,
            [nameof(EtlPipelineRunStreamRecord.CreatedAt)] = piece.CreatedAt,
            [ForPersonAloneColumn] = true,
        };
        var alone = Insert.Into<Dictionary<string, object?>>(ContainerName).DataStore(store).Path(PathName);
        return (returned.Length > 0 ? alone.Returning(returned) : alone).Value(values);
    }

    [ReturnsResultCodes(70853)]
    private Result NotWritten(Result written, EtlPipelineRunStreamRecord piece) =>
        Failure.From(RunStreamLog<RunStream>.NotWritten(_logger, piece.Kind, piece.ExecutionId, LoadFailureText.Of(written)));

    // The piece is kept; telling the person is best effort and never fails the step: what is not pushed is read from the stream after the last sequence the person holds. The sequence is the one
    // the table gave the row, which the insert answered.
    private async Task Push(
        IPipelineStatusBroadcaster broadcaster, EtlPipelineRunStreamRecord piece, bool forPersonAlone, IReadOnlyList<IReadOnlyDictionary<string, object?>>? answered,
        CancellationToken cancellationToken)
    {
        if (answered is not [{ } row] || !row.TryGetValue(nameof(EtlPipelineRunStreamRecord.RowId), out var given) || given is null)
        {
            _ = RunStreamLog<RunStream>.NotPushed(_logger, piece.PieceId, piece.ExecutionId, "the insert answered no sequence");
            return;
        }

        await broadcaster.BroadcastRunPiece(new PipelineRunPieceUpdate
        {
            ClaimRootId = piece.ClaimRootId,
            PersonId = piece.PersonId,
            Followers = forPersonAlone ? [] : await Followers(piece, cancellationToken).ConfigureAwait(false),
            Sequence = Convert.ToInt64(given, CultureInfo.InvariantCulture),
            ExecutionId = piece.ExecutionId,
            Kind = piece.Kind,
            StepName = piece.StepName,
            Text = piece.Text,
            CreatedAt = piece.CreatedAt,
        }, cancellationToken).ConfigureAwait(false);
    }

    // Who besides the person is given the piece now. An audience that cannot answer adds nobody.
    private async Task<IReadOnlyList<Guid>> Followers(EtlPipelineRunStreamRecord piece, CancellationToken cancellationToken)
    {
        var people = new HashSet<Guid>();
        foreach (var audience in _audiences)
        {
            var answer = await audience.Followers(piece.TenantId, piece.ClaimRootId, cancellationToken).ConfigureAwait(false);
            if (answer.HasSucceeded(out var followers) && followers is not null)
            {
                people.UnionWith(followers);
                continue;
            }

            // The piece still goes to its person and to who the other audiences name.
            answer.LogAndEnd(reason => RunStreamLog<RunStream>.AudienceNotRead(_logger, piece.ClaimRootId, reason.Message));
        }

        people.Remove(piece.PersonId);
        return [.. people];
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<RunStreamPiece>>> ReadAfter(
        Guid tenantId, Guid person, Guid executionId, long afterSequence, int? take, CancellationToken cancellationToken = default)
    {
        var store = _pipelineRuns.OperationalConnection;
        if (string.IsNullOrWhiteSpace(store))
        {
            return Failure.From(RunStreamLog<RunStream>.NoStore(_logger));
        }

        var reached = await _reach.ToRead(tenantId, "the read of a run's stream", cancellationToken).ConfigureAwait(false);
        if (!reached.IsSuccess)
        {
            return reached.PassUp<IReadOnlyList<RunStreamPiece>>();
        }

        var sized = await PageSize(tenantId, take, cancellationToken).ConfigureAwait(false);
        if (!sized.HasSucceeded(out var pageSize))
        {
            return sized.PassUp<IReadOnlyList<RunStreamPiece>>();
        }

        var first = await FirstOfChain(tenantId, executionId, cancellationToken).ConfigureAwait(false);
        if (!first.HasSucceeded(out var firstValue))
        {
            return first.PassUp<IReadOnlyList<RunStreamPiece>>();
        }

        var claimRootId = firstValue;
        var asked = Query.From<EtlPipelineRunStreamRecord>(store, PathName, ContainerName)
            .Where(r => r.TenantId).Equal(tenantId)
            .Where(r => r.ClaimRootId).Equal(claimRootId)
            .Where(r => r.RowId).GreaterThan(afterSequence);
        var read = await Rows(claimRootId, asked.OrderBy(r => r.RowId).Paging(0, pageSize).Build(), cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var rows) || rows is null)
        {
            return read.PassUp<IReadOnlyList<RunStreamPiece>>();
        }

        if (rows.Count > 0 && rows.Any(row => row.PersonId != person))
        {
            var allowed = await MayFollow(person, tenantId, claimRootId, cancellationToken).ConfigureAwait(false);
            if (!allowed)
            {
                return Failure.From(RunStreamLog<RunStream>.NotYours(_logger, person, claimRootId));
            }

            // Why read again and not filtered here: a page of pieces that are all the person's own would answer none, which says the stream has no more.
            read = await Rows(
                claimRootId,
                Query.From<EtlPipelineRunStreamRecord>(store, PathName, ContainerName)
                    .Where("TenantId", tenantId).Where("ClaimRootId", claimRootId).Where("RowId", FilterOperators.ByName("GreaterThan"), afterSequence).Where(ForPersonAloneColumn, false)
                    .OrderBy(r => r.RowId).Paging(0, pageSize).Build(),
                cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var shared) || shared is null)
            {
                return read.PassUp<IReadOnlyList<RunStreamPiece>>();
            }

            rows = shared;
        }

        return Result<IReadOnlyList<RunStreamPiece>>.Succeeded([.. rows.Select(row => new RunStreamPiece(row.RowId, row.ExecutionId, row.Kind, row.StepName, row.Text, row.CreatedAt))]);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<EtlPipelineRunStreamRecord>>> Rows(Guid claimRootId, DataGatewayCall query, CancellationToken cancellationToken)
    {
        var read = await _gateways.ByName(DataGatewayNames.HostServices).Execute<IEnumerable<EtlPipelineRunStreamRecord>>(query, cancellationToken).ConfigureAwait(false);
        if (read.IsCancelled)
        {
            return read.PassUp<IReadOnlyList<EtlPipelineRunStreamRecord>>();
        }

        return !read.HasSucceeded(out var rows) || rows is null
            ? Failure.From(RunStreamLog<RunStream>.NotRead(_logger, claimRootId, LoadFailureText.Of(read.WithoutValue())))
            : Result<IReadOnlyList<EtlPipelineRunStreamRecord>>.Succeeded([.. rows]);
    }

    // How many pieces one read gives: the tenant's page size, or fewer when the caller asks for fewer.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<int>> PageSize(Guid tenantId, int? take, CancellationToken cancellationToken)
    {
        var sized = await _settings.Read<int>(SettingDefinitions.RunStreamPageSize, tenantId, null, cancellationToken).ConfigureAwait(false);
        if (!sized.HasSucceeded(out var sizedValue) || sizedValue is not { } stated)
        {
            return sized.PassUp<int>();
        }

        if (!stated.TryGetValue(out var page) || page <= 0)
        {
            return Failure.From(RunStreamLog<RunStream>.SettingNotSet(_logger, SettingDefinitions.RunStreamPageSize, "read"));
        }

        return Result<int>.Succeeded(take is { } asked && asked > 0 && asked < page ? asked : page);
    }

    // Each restart's execution item states the run it restarts, so the walk goes back until an item states none. A run of another tenant answers the not-found of an unknown one, also to a caller whose tracker
    // reaches every tenant, because the pieces are read in the caller's tenant.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Guid>> FirstOfChain(Guid tenantId, Guid executionId, CancellationToken cancellationToken)
    {
        var walked = new HashSet<Guid>();
        var current = executionId;
        while (walked.Add(current))
        {
            var read = await _tracker.GetItem(current, cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var readValue) || readValue is not { } item)
            {
                return read.PassUp<Guid>();
            }

            if (item.TenantId != tenantId)
            {
                return Failure.From(OperationsLog<RunStream>.ExecutionItemNotFound(_logger, current));
            }

            if (!item.Parameters.TryGetValue(PipelineRunRequestStore.ContinuesRunParameter, out var stated))
            {
                return Result<Guid>.Succeeded(current);
            }

            if (!Guid.TryParse(Convert.ToString(stated, CultureInfo.InvariantCulture), out var before))
            {
                return Failure.From(RunStreamLog<RunStream>.ChainNotFollowed(_logger, executionId, $"run {current} states a run it restarts that is not an id"));
            }

            current = before;
        }

        return Failure.From(RunStreamLog<RunStream>.ChainNotFollowed(_logger, executionId, $"run {current} is restarted from itself"));
    }

    // An audience that cannot answer is not a yes: a person is followed only when one says so.
    private async Task<bool> MayFollow(Guid person, Guid tenantId, Guid claimRootId, CancellationToken cancellationToken)
    {
        foreach (var audience in _audiences)
        {
            var answer = await audience.MayFollow(person, tenantId, claimRootId, cancellationToken).ConfigureAwait(false);
            if (answer.HasSucceeded(out var answerValue) && answerValue)
            {
                return true;
            }

            // Another audience may still say yes, and one that cannot answer refuses nobody.
            answer.LogAndEnd(reason => RunStreamLog<RunStream>.AudienceNotAsked(_logger, claimRootId, reason.Message));
        }

        return false;
    }
}

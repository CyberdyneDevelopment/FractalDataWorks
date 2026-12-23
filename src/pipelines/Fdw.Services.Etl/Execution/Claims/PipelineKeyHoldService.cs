using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Extensions;
using Fdw.Conventions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution.Claims;

/// <summary>
/// The hold on a key (FDW-6939): a hold is placed and released by the OpsDb procedures <c>etl.PlaceKeyHold</c> and <c>etl.ReleaseKeyHold</c>, run through the data gateway as a command with scalar parameters against the
/// stored procedure container of the operational connection, and the holds that stand are read from the table <c>etl.PipelineKeyHold</c> through the same gateway (FDW-8012). The key is built by
/// <see cref="PipelineRunClaimKeys.Stated"/>, the same text the claim of a run states for it, and read back by <see cref="PipelineRunClaimKeys.TextOf"/>.
/// </summary>
/// <remarks>The service writes no SQL and no value of its own: the lock wait comes from <see cref="PipelineRunClaimSettings"/>, the host names the operational connection, and an answer it cannot read is a coded failure.</remarks>
public sealed class PipelineKeyHoldService : IPipelineKeyHolds
{
    private const string PlaceProcedure = "PlaceKeyHold";
    private const string ReleaseProcedure = "ReleaseKeyHold";
    private const string HoldContainer = "PipelineKeyHold";
    private const string TotalColumn = "Total";

    // The width of etl.PipelineKeyHold.Reason, which the procedure would cut a longer reason to. NVARCHAR counts UTF-16 units, as string.Length does.
    [FormatLimit("etl.PipelineKeyHold.Reason is an NVARCHAR(400) column, which holds no more than 400 UTF-16 units")]
    private const int MaxReasonLength = 400;

    private readonly IDataGateway _gateway;
    private readonly string? _operationalConnection;
    private readonly PipelineRunClaimSettingsHolder _holder;
    private readonly RunTenantReach _reach;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineKeyHoldService"/> class over the numbers the host reads when it starts.</summary>
    /// <param name="gateway">The gateway that runs the procedures.</param>
    /// <param name="operationalConnection">The name of the operational connection the host names; null when it names none.</param>
    /// <param name="holder">Holds the settings of the claim, of which the lock wait is used. They are read when a hold is placed or released, not when the service is made: a route builds
    /// its services while the host maps its routes, before the settings are read at start (FDW-9102).</param>
    /// <param name="reach">Checks the caller's tenant before a read or a write.</param>
    /// <param name="logger">The logger.</param>
    public PipelineKeyHoldService(IDataGateway gateway, string? operationalConnection, PipelineRunClaimSettingsHolder holder, RunTenantReach reach, ILogger<PipelineKeyHoldService>? logger = null)
    {
        _gateway = gateway;
        _operationalConnection = operationalConnection;
        _holder = holder;
        _reach = reach;
        _logger = logger ?? NullLogger<PipelineKeyHoldService>.Instance;
    }

    /// <summary>Initializes a new instance of the <see cref="PipelineKeyHoldService"/> class over settings already in hand.</summary>
    /// <param name="gateway">The gateway that runs the procedures.</param>
    /// <param name="operationalConnection">The name of the operational connection the host names; null when it names none.</param>
    /// <param name="settings">The settings of the claim, of which the lock wait is used.</param>
    /// <param name="reach">Checks the caller's tenant before a read or a write.</param>
    /// <param name="logger">The logger.</param>
    public PipelineKeyHoldService(IDataGateway gateway, string? operationalConnection, PipelineRunClaimSettings settings, RunTenantReach reach, ILogger<PipelineKeyHoldService>? logger = null)
        : this(gateway, operationalConnection, PipelineRunClaimSettingsHolder.Of(settings), reach, logger)
    {
    }

    /// <inheritdoc />
    public async Task<IGenericResult<PipelineKeyHold>> Place(Guid tenantId, string key, Guid heldBy, string reason, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return GenericResult<PipelineKeyHold>.Failure(PipelineRunClaimLog.HoldReasonMissing(_logger, key));

        if (reason.Length > MaxReasonLength)
            return GenericResult<PipelineKeyHold>.Failure(PipelineRunClaimLog.HoldReasonTooLong(_logger, reason.Length, MaxReasonLength));

        if (_operationalConnection is not { Length: > 0 } connection)
            return GenericResult<PipelineKeyHold>.Failure(PipelineRunClaimLog.OperationalConnectionNotNamed(_logger, PlaceProcedure));

        var reached = await _reach.ToChange(tenantId, "the placing of a hold on a key", cancellationToken).ConfigureAwait(false);
        if (reached.IsFailure)
            return reached.ToNewResult<PipelineKeyHold>();

        var stated = PipelineRunClaimKeys.Stated(tenantId, key, _logger);
        if (stated.IsFailure || stated.Value is not { } held)
            return stated.ToNewResult<PipelineKeyHold>();

        var answered = await Run(
            connection,
            PlaceProcedure,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["TenantId"] = tenantId,
                ["ClaimKey"] = held.ClaimKey,
                ["HeldBy"] = heldBy,
                ["Reason"] = reason,
                ["LockTimeoutMilliseconds"] = _holder.Settings.LockTimeoutMilliseconds,
            },
            cancellationToken).ConfigureAwait(false);
        if (answered.IsFailure || answered.Value is not { } rows)
            return answered.ToNewResult<PipelineKeyHold>();

        if (rows.FirstOrDefault(row => row.ContainsKey("Placed")) is not { } stateRow)
            return GenericResult<PipelineKeyHold>.Failure(PipelineRunClaimLog.AnswerNotReadable(_logger, PlaceProcedure, "Placed", "the procedure answered no row"));

        if (stateRow["HeldBy"] is not Guid standingHolder || stateRow["HeldAt"] is not DateTimeOffset at)
            return GenericResult<PipelineKeyHold>.Failure(PipelineRunClaimLog.AnswerNotReadable(_logger, PlaceProcedure, "HeldBy or HeldAt", "it is not a Guid and a time"));

        var standing = new PipelineKeyHold(standingHolder, at, Text(stateRow, "Reason"));
        return Convert.ToBoolean(stateRow["Placed"], CultureInfo.InvariantCulture)
            ? GenericResult<PipelineKeyHold>.Success(standing)
            : GenericResult<PipelineKeyHold>.Failure(PipelineRunClaimLog.KeyAlreadyHeld(_logger, key, standing.HeldBy, standing.HeldAt.ToString("O", CultureInfo.InvariantCulture), standing.Reason));
    }

    /// <inheritdoc />
    public async Task<IGenericResult<PipelineKeyHoldReleased>> Release(Guid tenantId, string key, CancellationToken cancellationToken = default)
    {
        if (_operationalConnection is not { Length: > 0 } connection)
            return GenericResult<PipelineKeyHoldReleased>.Failure(PipelineRunClaimLog.OperationalConnectionNotNamed(_logger, ReleaseProcedure));

        var reached = await _reach.ToChange(tenantId, "the release of a hold on a key", cancellationToken).ConfigureAwait(false);
        if (reached.IsFailure)
            return reached.ToNewResult<PipelineKeyHoldReleased>();

        var stated = PipelineRunClaimKeys.Stated(tenantId, key, _logger);
        if (stated.IsFailure || stated.Value is not { } held)
            return stated.ToNewResult<PipelineKeyHoldReleased>();

        var answered = await Run(
            connection,
            ReleaseProcedure,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["TenantId"] = tenantId,
                ["ClaimKey"] = held.ClaimKey,
                ["LockTimeoutMilliseconds"] = _holder.Settings.LockTimeoutMilliseconds,
            },
            cancellationToken).ConfigureAwait(false);
        if (answered.IsFailure || answered.Value is not { } rows)
            return answered.ToNewResult<PipelineKeyHoldReleased>();

        if (rows.FirstOrDefault(row => row.ContainsKey("Released")) is not { } releasedRow)
            return GenericResult<PipelineKeyHoldReleased>.Failure(PipelineRunClaimLog.AnswerNotReadable(_logger, ReleaseProcedure, "Released", "the procedure answered no row"));

        if (!Convert.ToBoolean(releasedRow["Released"], CultureInfo.InvariantCulture))
            return GenericResult<PipelineKeyHoldReleased>.Failure(PipelineRunClaimLog.KeyNotHeld(_logger, key));

        if (releasedRow["HeldBy"] is not Guid placedBy)
            return GenericResult<PipelineKeyHoldReleased>.Failure(PipelineRunClaimLog.AnswerNotReadable(_logger, ReleaseProcedure, "HeldBy", "it is not a Guid"));

        var promoted = rows.Where(row => !row.ContainsKey("Released"))
            .Select(row => new PipelinePromotedRun(Guid.Parse(Text(row, "ExecutionId")), Text(row, "ExecutingHost"), row["ExecutingSlot"] is null or DBNull ? null : Text(row, "ExecutingSlot")))
            .ToList();
        return GenericResult<PipelineKeyHoldReleased>.Success(new PipelineKeyHoldReleased(placedBy, promoted));
    }

    /// <inheritdoc />
    public async Task<IGenericResult<PipelineKeyHoldPage>> List(Guid tenantId, int skip, int take, CancellationToken cancellationToken = default)
    {
        if (_operationalConnection is not { Length: > 0 } connection)
            return GenericResult<PipelineKeyHoldPage>.Failure(PipelineRunClaimLog.OperationalConnectionNotNamed(_logger, HoldContainer));

        var reached = await _reach.ToRead(tenantId, "the list of the holds on keys", cancellationToken).ConfigureAwait(false);
        if (reached.IsFailure)
            return reached.ToNewResult<PipelineKeyHoldPage>();

        var read = await _gateway.Execute<IEnumerable<EtlPipelineKeyHoldRecord>>(
            Query.From<EtlPipelineKeyHoldRecord>(connection, "etl", HoldContainer)
                .Where(r => r.TenantId).Equal(tenantId)
                .OrderBy(r => r.HeldAt)
                .OrderBy(r => r.ClaimKey)
                .Paging(skip, take)
                .Build(),
            cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
            return read.ToNewResult<PipelineKeyHoldPage>();
        if (read.Value is not { } rows)
            return GenericResult<PipelineKeyHoldPage>.Failure(PipelineRunClaimLog.HoldsNotRead(_logger, "the read of the page answered nothing"));

        var holds = new List<PipelineKeyStandingHold>();
        foreach (var row in rows)
        {
            var text = PipelineRunClaimKeys.TextOf(tenantId, row.ClaimKey, _logger);
            if (text.IsFailure || text.Value is not { } key)
                return text.ToNewResult<PipelineKeyHoldPage>();

            holds.Add(new PipelineKeyStandingHold(key, row.HeldBy, row.HeldAt, row.Reason));
        }

        var total = await Count(connection, tenantId, cancellationToken).ConfigureAwait(false);
        return total.IsFailure
            ? total.ToNewResult<PipelineKeyHoldPage>()
            : GenericResult<PipelineKeyHoldPage>.Success(new PipelineKeyHoldPage(holds, total.Value));
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyDictionary<PipelineTenantKey, PipelineKeyStandingHold>>> Standing(IReadOnlyCollection<PipelineTenantKey> keys, CancellationToken cancellationToken = default)
    {
        // The keys are of runs the caller already reads: the run queue lists a platform administrator every tenant's runs, which the tenant check here would refuse.
        if (keys.Count == 0)
            return GenericResult<IReadOnlyDictionary<PipelineTenantKey, PipelineKeyStandingHold>>.Success(new Dictionary<PipelineTenantKey, PipelineKeyStandingHold>());

        if (_operationalConnection is not { Length: > 0 } connection)
            return GenericResult<IReadOnlyDictionary<PipelineTenantKey, PipelineKeyStandingHold>>.Failure(PipelineRunClaimLog.OperationalConnectionNotNamed(_logger, HoldContainer));

        var asked = AskedByClaimKey(keys);
        if (asked.IsFailure || asked.Value is not { } wanted)
            return asked.ToNewResult<IReadOnlyDictionary<PipelineTenantKey, PipelineKeyStandingHold>>();

        var read = await _gateway.Execute<IEnumerable<EtlPipelineKeyHoldRecord>>(
            Query.From<EtlPipelineKeyHoldRecord>(connection, "etl", HoldContainer)
                .Where(r => r.TenantId).In(keys.Select(key => key.TenantId).Distinct().ToArray())
                .Where(r => r.ClaimKey).In(wanted.Keys.ToArray())
                .Build(),
            cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
            return read.ToNewResult<IReadOnlyDictionary<PipelineTenantKey, PipelineKeyStandingHold>>();

        return read.Value is { } rows
            ? Matched(rows, wanted)
            : GenericResult<IReadOnlyDictionary<PipelineTenantKey, PipelineKeyStandingHold>>.Failure(PipelineRunClaimLog.HoldsNotRead(_logger, "the read of the keys' holds answered nothing"));
    }

    // The keys asked for under the claim key each is stored as. Two keys the database holds equal, or whose stored forms are one text, share one entry, so both are told of the one hold.
    private IGenericResult<Dictionary<string, List<PipelineTenantKey>>> AskedByClaimKey(IReadOnlyCollection<PipelineTenantKey> keys)
    {
        var asked = new Dictionary<string, List<PipelineTenantKey>>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in keys.Distinct())
        {
            var stated = PipelineRunClaimKeys.Stated(key.TenantId, key.Key, _logger);
            if (stated.IsFailure || stated.Value is not { } claim)
                return stated.ToNewResult<Dictionary<string, List<PipelineTenantKey>>>();

            var compared = PipelineRunClaimKeys.StoredForm(claim.ClaimKey).TrimEnd(' ');
            if (!asked.TryGetValue(compared, out var same))
                asked[compared] = same = [];

            same.Add(key);
        }

        return GenericResult<Dictionary<string, List<PipelineTenantKey>>>.Success(asked);
    }

    private IGenericResult<IReadOnlyDictionary<PipelineTenantKey, PipelineKeyStandingHold>> Matched(IEnumerable<EtlPipelineKeyHoldRecord> rows, Dictionary<string, List<PipelineTenantKey>> asked)
    {
        var held = new Dictionary<PipelineTenantKey, PipelineKeyStandingHold>();
        foreach (var row in rows)
        {
            if (!asked.TryGetValue(row.ClaimKey.TrimEnd(' '), out var wanted))
                return GenericResult<IReadOnlyDictionary<PipelineTenantKey, PipelineKeyStandingHold>>.Failure(PipelineRunClaimLog.HoldsNotRead(_logger, $"the stored key '{row.ClaimKey}' is none of the keys asked for"));

            var text = PipelineRunClaimKeys.TextOf(row.TenantId, row.ClaimKey, _logger);
            if (text.IsFailure || text.Value is not { } stored)
                return text.ToNewResult<IReadOnlyDictionary<PipelineTenantKey, PipelineKeyStandingHold>>();

            foreach (var key in wanted)
                held[key] = new PipelineKeyStandingHold(stored, row.HeldBy, row.HeldAt, row.Reason);
        }

        return GenericResult<IReadOnlyDictionary<PipelineTenantKey, PipelineKeyStandingHold>>.Success(held);
    }

    private async Task<IGenericResult<int>> Count(string connection, Guid tenantId, CancellationToken cancellationToken)
    {
        var counted = await _gateway.Execute<IEnumerable<Dictionary<string, object?>>>(
            new QueryCommand<Dictionary<string, object?>>
            {
                Filter = new FilterExpression
                {
                    Root = new FilterCondition { PropertyName = nameof(EtlPipelineKeyHoldRecord.TenantId), Operator = FilterOperators.ByName("Equal"), Value = tenantId },
                },
                Aggregation = new AggregationExpression
                {
                    GroupByFields = [],
                    Aggregations = new Dictionary<string, string>(StringComparer.Ordinal) { [TotalColumn] = "COUNT(*)" },
                },
            },
            new DataStoreTarget(connection, "etl", HoldContainer),
            cancellationToken).ConfigureAwait(false);
        if (counted.IsFailure)
            return counted.ToNewResult<int>();

        return counted.Value?.FirstOrDefault() is { } row && row.TryGetValue(TotalColumn, out var total) && total is IConvertible number
            ? GenericResult<int>.Success(checked((int)Convert.ToInt64(number, CultureInfo.InvariantCulture)))
            : GenericResult<int>.Failure(PipelineRunClaimLog.HoldsNotRead(_logger, "the count of the holds answered no number"));
    }

    private async Task<IGenericResult<List<Dictionary<string, object?>>>> Run(
        string connection, string procedure, IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken)
    {
        var ran = await _gateway.Execute<IEnumerable<Dictionary<string, object?>>>(
            new ExecuteProcedureCommand<Dictionary<string, object?>> { Parameters = parameters },
            new DataStoreTarget(connection, "etl", procedure),
            cancellationToken).ConfigureAwait(false);

        return ran.IsFailure || ran.Value is not { } rows
            ? ran.ToNewResult<List<Dictionary<string, object?>>>()
            : GenericResult<List<Dictionary<string, object?>>>.Success(new List<Dictionary<string, object?>>(rows));
    }

    private static string Text(Dictionary<string, object?> row, string column) => Convert.ToString(row[column], CultureInfo.InvariantCulture) ?? string.Empty;
}

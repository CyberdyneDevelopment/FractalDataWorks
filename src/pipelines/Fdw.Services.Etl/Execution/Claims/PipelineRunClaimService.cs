using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution.Claims;

/// <summary>
/// The durable claim of pipeline runs (FDW-6629): each call is one of the OpsDb procedures <c>etl.ClaimPipelineRun</c>, <c>etl.RenewPipelineRunClaims</c> and <c>etl.ReleasePipelineRunClaims</c>,
/// run through the data gateway as a command with scalar parameters against the stored procedure container of the operational connection. The keys travel as ONE json text the procedure reads.
/// </summary>
/// <remarks>
/// The service writes no SQL and no value of its own: the numbers come from <see cref="PipelineRunClaimSettings"/>, the host names the operational connection, and an answer it cannot read is a
/// coded failure and never a claim. The procedures answer rows of different shapes in one list (the connection reads every result set); a row with a <c>TenantId</c> is a lapsed claim, a row with
/// <c>Ahead</c> is the state of a claim, a row with <c>Renewed</c> a renewal and any other row a promotion.
/// </remarks>
public sealed class PipelineRunClaimService : IPipelineRunClaimService, IPipelineRunClaimReader
{
    private const string ClaimProcedure = "ClaimPipelineRun";
    private const string RenewProcedure = "RenewPipelineRunClaims";
    private const string ReleaseProcedure = "ReleasePipelineRunClaims";
    private const string NoClaim = "None";

    private readonly IDataGateway _gateway;
    private readonly string? _operationalConnection;
    private readonly PipelineRunClaimSettingsHolder _holder;
    private readonly RunTenantReach _reach;
    private readonly ILogger<PipelineRunClaimService> _logger;
    private readonly IPipelineLapsedClaims? _lapsed;

    // The runs claimed here after the check of the tenant: a renewal and a release state no tenant.
    private readonly ConcurrentDictionary<Guid, byte> _claimed = new();

    /// <summary>Initializes a new instance of the <see cref="PipelineRunClaimService"/> class over the numbers the host reads when it starts.</summary>
    /// <param name="gateway">The gateway that runs the procedures.</param>
    /// <param name="operationalConnection">The name of the operational connection the host names; null when it names none.</param>
    /// <param name="holder">Holds the four numbers of the claim. They are read when a claim is made, renewed or released, not when the service is made: a route builds its services while
    /// the host maps its routes, before the settings are read at start (FDW-9102).</param>
    /// <param name="reach">Checks the caller's tenant before a read or a write.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="lapsed">Takes the lapsed claims every procedure answers (FDW-6986); null for a caller that has nothing to do with them.</param>
    public PipelineRunClaimService(
        IDataGateway gateway, string? operationalConnection, PipelineRunClaimSettingsHolder holder, RunTenantReach reach, ILogger<PipelineRunClaimService>? logger = null, IPipelineLapsedClaims? lapsed = null)
    {
        _lapsed = lapsed;
        _gateway = gateway;
        _operationalConnection = operationalConnection;
        _holder = holder;
        _reach = reach;
        _logger = logger ?? NullLogger<PipelineRunClaimService>.Instance;
    }

    /// <summary>Initializes a new instance of the <see cref="PipelineRunClaimService"/> class over settings already in hand.</summary>
    /// <param name="gateway">The gateway that runs the procedures.</param>
    /// <param name="operationalConnection">The name of the operational connection the host names; null when it names none.</param>
    /// <param name="settings">The four numbers of the claim.</param>
    /// <param name="reach">Checks the caller's tenant before a read or a write.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="lapsed">Takes the lapsed claims every procedure answers (FDW-6986); null for a caller that has nothing to do with them.</param>
    public PipelineRunClaimService(
        IDataGateway gateway, string? operationalConnection, PipelineRunClaimSettings settings, RunTenantReach reach, ILogger<PipelineRunClaimService>? logger = null, IPipelineLapsedClaims? lapsed = null)
        : this(gateway, operationalConnection, PipelineRunClaimSettingsHolder.Of(settings), reach, logger, lapsed)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<PipelineRunClaimOutcome>> Claim(PipelineRunClaimRequest request, CancellationToken cancellationToken = default)
    {
        if (request.Keys.Count == 0)
            return Result<PipelineRunClaimOutcome>.Succeeded(new PipelineRunClaimOutcome(request.ExecutionId, PipelineRunClaimStates.ByName("Claimed"), 0, []));

        if (_operationalConnection is not { Length: > 0 } connection)
            return Failure.From(PipelineRunClaimLog<PipelineRunClaimService>.OperationalConnectionNotNamed(_logger, ClaimProcedure));

        var reached = await _reach.ToChange(request.TenantId, "the claim of a run", cancellationToken).ConfigureAwait(false);
        if (!reached.IsSuccess)
            return reached.PassUp<PipelineRunClaimOutcome>();

        // Before the procedure is called: a call that is cancelled can leave rows, which its caller releases.
        _ = _claimed.TryAdd(request.ExecutionId, 0);
        var answered = await Run(
            connection,
            ClaimProcedure,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["TenantId"] = request.TenantId,
                ["ExecutionId"] = request.ExecutionId,
                ["PipelineId"] = request.PipelineId,
                ["Keys"] = JsonSerializer.Serialize(request.Keys.Select(key => new { keyType = key.Type.Name, claimKey = key.ClaimKey, cap = key.Cap })),
                ["ExecutingHost"] = request.ExecutingHost,
                ["ExecutingSlot"] = request.ExecutingSlot,
                ["LeaseSeconds"] = _holder.Settings.LeaseSeconds,
                ["LockTimeoutMilliseconds"] = _holder.Settings.LockTimeoutMilliseconds,
            },
            cancellationToken).ConfigureAwait(false);
        if (!answered.HasSucceeded(out var answeredValue) || answeredValue is not { } rows)
            return answered.PassUp<PipelineRunClaimOutcome>();

        if (rows.FirstOrDefault(row => row.ContainsKey("Ahead")) is not { } stateRow)
            return Failure.From(PipelineRunClaimLog<PipelineRunClaimService>.ProcedureAnsweredNoState(_logger, ClaimProcedure, request.ExecutionId));

        var stateText = Text(stateRow, "State");
        var state = PipelineRunClaimStates.ByName(stateText);
        if (ReferenceEquals(state, PipelineRunClaimStates.NotFound))
            return Failure.From(PipelineRunClaimLog<PipelineRunClaimService>.ProcedureAnsweredUnknownState(_logger, ClaimProcedure, request.ExecutionId, stateText));

        var lapsed = Lapsed(rows, ClaimProcedure);
        if (!lapsed.HasSucceeded(out var lapsedValue) || lapsedValue is not { } lapsedClaims)
            return lapsed.PassUp<PipelineRunClaimOutcome>();

        _lapsed?.Seen(lapsedClaims);

        return Result<PipelineRunClaimOutcome>.Succeeded(new PipelineRunClaimOutcome(
            request.ExecutionId,
            state,
            Convert.ToInt32(stateRow["Ahead"], CultureInfo.InvariantCulture),
            lapsedClaims));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<PipelineRunRenewed>> Renew(IReadOnlyList<Guid> executionIds, string executingHost, string? executingSlot, CancellationToken cancellationToken = default)
    {
        if (_operationalConnection is not { Length: > 0 } connection)
            return Failure.From(PipelineRunClaimLog<PipelineRunClaimService>.OperationalConnectionNotNamed(_logger, RenewProcedure));

        // A renewal of no run is the sweep for lapsed claims, which is the host's own work.
        if (!_reach.IsSystem && (executionIds.Count == 0 || executionIds.Any(id => !_claimed.ContainsKey(id))))
            return Failure.From(RunTenantReachLog<PipelineRunClaimService>.ClaimNotCallers(_logger, RenewProcedure));

        var answered = await Run(
            connection,
            RenewProcedure,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["ExecutionIds"] = JsonSerializer.Serialize(executionIds),
                ["ExecutingHost"] = executingHost,
                ["ExecutingSlot"] = executingSlot,
                ["LeaseSeconds"] = _holder.Settings.LeaseSeconds,
                ["LockTimeoutMilliseconds"] = _holder.Settings.LockTimeoutMilliseconds,
            },
            cancellationToken).ConfigureAwait(false);
        if (!answered.HasSucceeded(out var answeredValue) || answeredValue is not { } rows)
            return answered.PassUp<PipelineRunRenewed>();

        var lapsed = Lapsed(rows, RenewProcedure);
        if (!lapsed.HasSucceeded(out var lapsedValue) || lapsedValue is not { } lapsedClaims)
            return lapsed.PassUp<PipelineRunRenewed>();

        _lapsed?.Seen(lapsedClaims);

        return Result<PipelineRunRenewed>.Succeeded(new PipelineRunRenewed(
            [.. rows.Where(row => row.ContainsKey("Renewed")).Select(row => new PipelineRunRenewal(Id(row), Convert.ToInt32(row["Renewed"], CultureInfo.InvariantCulture) != 0))],
            lapsedClaims));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<PipelineRunReleased>> Release(Guid executionId, CancellationToken cancellationToken = default)
    {
        if (_operationalConnection is not { Length: > 0 } connection)
            return Failure.From(PipelineRunClaimLog<PipelineRunClaimService>.OperationalConnectionNotNamed(_logger, ReleaseProcedure));

        if (!_reach.IsSystem && !_claimed.ContainsKey(executionId))
            return Failure.From(RunTenantReachLog<PipelineRunClaimService>.ClaimNotCallers(_logger, ReleaseProcedure));

        var answered = await Run(
            connection,
            ReleaseProcedure,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["ExecutionId"] = executionId,
                ["LockTimeoutMilliseconds"] = _holder.Settings.LockTimeoutMilliseconds,
            },
            cancellationToken).ConfigureAwait(false);
        if (!answered.HasSucceeded(out var answeredValue) || answeredValue is not { } rows)
            return answered.PassUp<PipelineRunReleased>();

        var lapsed = Lapsed(rows, ReleaseProcedure);
        if (!lapsed.HasSucceeded(out var lapsedValue) || lapsedValue is not { } lapsedClaims)
            return lapsed.PassUp<PipelineRunReleased>();

        _lapsed?.Seen(lapsedClaims);

        return Result<PipelineRunReleased>.Succeeded(new PipelineRunReleased(
            [.. rows.Where(row => !row.ContainsKey("TenantId")).Select(row => new PipelinePromotedRun(Id(row), Text(row, "ExecutingHost"), NullableText(row, "ExecutingSlot")))],
            lapsedClaims));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> IsHeld(Guid tenantId, Guid executionId, CancellationToken cancellationToken = default)
    {
        if (_operationalConnection is not { Length: > 0 } connection)
            return Failure.From(PipelineRunClaimLog<PipelineRunClaimService>.OperationalConnectionNotNamed(_logger, ClaimProcedure));

        var reached = await _reach.ToRead(tenantId, "the claim of a run", cancellationToken).ConfigureAwait(false);
        if (!reached.IsSuccess)
            return reached.PassUp<bool>();

        // Asked with no key and for no host, the claim procedure writes no row and renews no lease. It removes the lapsed claims and answers where the run's own claim stands.
        var answered = await Run(
            connection,
            ClaimProcedure,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["TenantId"] = tenantId,
                ["ExecutionId"] = executionId,
                ["PipelineId"] = Guid.Empty,
                ["Keys"] = "[]",
                ["ExecutingHost"] = string.Empty,
                ["ExecutingSlot"] = null,
                ["LeaseSeconds"] = _holder.Settings.LeaseSeconds,
                ["LockTimeoutMilliseconds"] = _holder.Settings.LockTimeoutMilliseconds,
            },
            cancellationToken).ConfigureAwait(false);
        if (!answered.HasSucceeded(out var answeredValue) || answeredValue is not { } rows)
            return answered.PassUp<bool>();

        if (rows.FirstOrDefault(row => row.ContainsKey("Ahead")) is not { } stateRow)
            return Failure.From(PipelineRunClaimLog<PipelineRunClaimService>.ProcedureAnsweredNoState(_logger, ClaimProcedure, executionId));

        var lapsed = Lapsed(rows, ClaimProcedure);
        if (!lapsed.HasSucceeded(out var lapsedValue) || lapsedValue is not { } lapsedClaims)
            return lapsed.PassUp<bool>();

        _lapsed?.Seen(lapsedClaims);
        return Result<bool>.Succeeded(!string.Equals(Text(stateRow, "State"), NoClaim, StringComparison.Ordinal));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<List<Dictionary<string, object?>>>> Run(
        string connection, string procedure, IReadOnlyDictionary<string, object?> parameters, CancellationToken cancellationToken)
    {
        var ran = await _gateway.Execute<IEnumerable<Dictionary<string, object?>>>(
            new ExecuteProcedureCommand<Dictionary<string, object?>> { Parameters = parameters },
            new DataStoreTarget(connection, "etl", procedure),
            cancellationToken).ConfigureAwait(false);

        return !ran.HasSucceeded(out var ranValue) || ranValue is not { } rows
            ? ran.PassUp<List<Dictionary<string, object?>>>()
            : Result<List<Dictionary<string, object?>>>.Succeeded(new List<Dictionary<string, object?>>(rows));
    }

    [ReturnsResultCodes(60869)]
    private Result<IReadOnlyList<PipelineRunLapsedClaim>> Lapsed(List<Dictionary<string, object?>> rows, string procedure)
    {
        var lapsed = new List<PipelineRunLapsedClaim>();
        foreach (var row in rows.Where(row => row.ContainsKey("TenantId")))
        {
            if (row["TenantId"] is not Guid tenant || row["PipelineId"] is not Guid pipeline)
                return Failure.From(PipelineRunClaimLog<PipelineRunClaimService>.AnswerNotReadable(_logger, procedure, "TenantId or PipelineId", "it is not a Guid"));

            lapsed.Add(new PipelineRunLapsedClaim(Id(row), tenant, pipeline, Text(row, "ExecutingHost"), NullableText(row, "ExecutingSlot"), Text(row, "State")));
        }

        return Result<IReadOnlyList<PipelineRunLapsedClaim>>.Succeeded(lapsed);
    }

    private static Guid Id(Dictionary<string, object?> row) => Guid.Parse(Text(row, "ExecutionId"));

    private static string Text(Dictionary<string, object?> row, string column) => Convert.ToString(row[column], CultureInfo.InvariantCulture) ?? string.Empty;

    private static string? NullableText(Dictionary<string, object?> row, string column) => row[column] is null or DBNull ? null : Convert.ToString(row[column], CultureInfo.InvariantCulture);
}

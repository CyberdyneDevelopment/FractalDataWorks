using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// The runs the host accepted before it last stopped, taken up when the run executor starts (FDW-3216), and only by the live copy of an A/B
/// slot app (FDW-8432).
/// </summary>
/// <remarks>
/// The stored runs are this host's by its application name, which both copies of a slot app share, so a standby copy that took them up
/// would start the live copy's runs again and close the ones it is running as interrupted. A copy that is standby, or whose role cannot be
/// read, as the executor starts takes up nothing and says so; the runs stay stored for the copy that accepted them. A copy swapped live
/// later starts the ones that never started through <see cref="PipelineStoredRunStartService"/> (FDW-10331). A host with no slot file is not gated.
/// </remarks>
internal sealed class StoredRunsAtStart
{
    private readonly IPipelineRunRequestStore _requests;
    private readonly IPipelineRunHolds _holds;
    private readonly IServiceScopeFactory _scopes;
    private readonly ISlotRole _role;
    private readonly ILogger<StoredRunsAtStart> _logger;
    private IReadOnlyList<InterruptedRun> _cutOff = [];

    /// <summary>Initializes a new instance of the <see cref="StoredRunsAtStart"/> class.</summary>
    /// <param name="requests">The store the runs were kept in.</param>
    /// <param name="holds">The approval holds the runs waiting for approval go back into.</param>
    /// <param name="scopes">The scopes the runs that were cut off are started again in.</param>
    /// <param name="role">The role of this copy, asked once, as the executor starts.</param>
    /// <param name="logger">The executor's logger.</param>
    public StoredRunsAtStart(IPipelineRunRequestStore requests, IPipelineRunHolds holds, IServiceScopeFactory scopes, ISlotRole role, ILogger<StoredRunsAtStart> logger)
    {
        _requests = requests;
        _holds = holds;
        _scopes = scopes;
        _role = role;
        _logger = logger;
    }

    /// <summary>
    /// The runs the host accepted before it last stopped and did not start, oldest first, each held run with the time it was held until (FDW-3216); none on a
    /// copy that is not live. A live copy that cannot read them fails with the store's own messages after its own, and the host does not start (FDW-8827): their records stay
    /// as they are, and the next start reads them again.
    /// </summary>
    /// <param name="stoppingToken">The host's stopping token.</param>
    /// <returns>The runs to start, the ones that were cut off first; or the failure of reading them.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<PipelineExecutionRequest>>> TakeUp(CancellationToken stoppingToken = default)
    {
        var mayRun = _role.BackgroundWorkMayRun();
        if (mayRun.IsCancelled)
        {
            return mayRun.PassUp<IReadOnlyList<PipelineExecutionRequest>>();
        }

        if (!mayRun.HasSucceeded(out var mayRunValue))
        {
            // The host starts without them; the slot role has logged why it could not be read, and the live copy takes the runs up.
            mayRun.LogAndEnd(_ => PipelineRunRecoveryLog<StoredRunsAtStart>.RoleUnknownTakesUpNoStoredRun(_logger));
            return Result<IReadOnlyList<PipelineExecutionRequest>>.Succeeded([]);
        }

        if (mayRunValue is not true)
        {
            PipelineRunRecoveryLog<StoredRunsAtStart>.StandbyTakesUpNoStoredRun(_logger);
            return Result<IReadOnlyList<PipelineExecutionRequest>>.Succeeded([]);
        }

        var recovery = await _requests.Recover(stoppingToken).ConfigureAwait(false);
        if (recovery.IsCancelled)
        {
            return recovery.PassUp<IReadOnlyList<PipelineExecutionRequest>>();
        }

        if (!recovery.HasSucceeded(out var recoveryValue) || recoveryValue is null)
        {
            return Failure.From(
                [PipelineRunRecoveryLog<StoredRunsAtStart>.RecoveryFailed(_logger, recovery.CurrentMessage), .. recovery.PassUp().Messages]);
        }

        PipelineRunRecoveryLog<StoredRunsAtStart>.RunsRecovered(
            _logger, recoveryValue.Requests.Count, recoveryValue.Requests.Count(request => request.HeldUntil is not null), recoveryValue.Approvals.Count,
            recoveryValue.WithoutRequest);
        if (recoveryValue.Interrupted.Count > 0)
        {
            PipelineRunRecoveryLog<StoredRunsAtStart>.RunsWereRunning(_logger, recoveryValue.Interrupted.Count);
        }

        foreach (var approval in recoveryValue.Approvals)
        {
            if (_holds.Hold(approval))
            {
                PipelineRunRecoveryLog<StoredRunsAtStart>.ApprovalWaitsAgain(_logger, approval.ExecutionId, approval.PipelineName);
            }
        }

        foreach (var request in recoveryValue.Requests)
        {
            PipelineRunRecoveryLog<StoredRunsAtStart>.RunTakenUp(
                _logger, request.ExecutionId, request.PipelineName, request.HeldUntil is { } until ? "held until " + until.ToString("O", CultureInfo.InvariantCulture) : "waiting for its turn");
        }

        _cutOff = recoveryValue.Interrupted;
        var again = await StartCutOffRuns(stoppingToken).ConfigureAwait(false);
        return again.HasSucceeded(out var started) && started is not null
            ? Result<IReadOnlyList<PipelineExecutionRequest>>.Succeeded([.. started, .. recoveryValue.Requests])
            : again.PassUp<IReadOnlyList<PipelineExecutionRequest>>();
    }

    /// <summary>Gets whether cut-off runs wait for their restart limit to be read.</summary>
    public bool HasCutOffRunsLeft => _cutOff.Count > 0;

    /// <summary>Looks again at the cut-off runs whose restart limit could not be read (FDW-10818), on the live copy only.</summary>
    /// <param name="stoppingToken">The host's stopping token.</param>
    /// <returns>The runs to start.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<PipelineExecutionRequest>>> LookAgain(CancellationToken stoppingToken = default)
    {
        var mayRun = _role.BackgroundWorkMayRun();
        if (mayRun.IsCancelled)
        {
            return mayRun.PassUp<IReadOnlyList<PipelineExecutionRequest>>();
        }

        if (!mayRun.HasSucceeded(out var isLive))
        {
            // The runs stay for the next pass; the slot role has logged why it could not be read.
            mayRun.LogAndEnd(_ => SlotRoleLog<StoredRunsAtStart>.PassSkippedRoleUnknown(_logger, nameof(StoredRunsAtStart)));
            return Result<IReadOnlyList<PipelineExecutionRequest>>.Succeeded([]);
        }

        if (!isLive)
        {
            SlotRoleLog<StoredRunsAtStart>.PassSkippedStandby(_logger, nameof(StoredRunsAtStart));
            return Result<IReadOnlyList<PipelineExecutionRequest>>.Succeeded([]);
        }

        return await StartCutOffRuns(stoppingToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<PipelineExecutionRequest>>> StartCutOffRuns(CancellationToken stoppingToken)
    {
        var again = await new PipelineCutOffRuns(_requests, _scopes, _logger).StartAgain(_cutOff, stoppingToken).ConfigureAwait(false);
        if (again.IsCancelled)
        {
            return again;
        }

        if (!again.HasSucceeded(out var started) || started is null)
        {
            // An unread limit stops neither the host nor the other stored runs: the cut-off runs stay for the next pass.
            again.PassUp().LogAndEnd(reason => PipelineRunRecoveryLog<StoredRunsAtStart>.CutOffRunsStay(_logger, _cutOff.Count, reason.Message));
            return Result<IReadOnlyList<PipelineExecutionRequest>>.Succeeded([]);
        }

        _cutOff = [];
        return again;
    }
}

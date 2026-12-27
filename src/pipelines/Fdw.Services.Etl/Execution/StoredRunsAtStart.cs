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
    private readonly ILogger _logger;
    private IReadOnlyList<InterruptedRun> _cutOff = [];

    /// <summary>Initializes a new instance of the <see cref="StoredRunsAtStart"/> class.</summary>
    /// <param name="requests">The store the runs were kept in.</param>
    /// <param name="holds">The approval holds the runs waiting for approval go back into.</param>
    /// <param name="scopes">The scopes the runs that were cut off are started again in.</param>
    /// <param name="role">The role of this copy, asked once, as the executor starts.</param>
    /// <param name="logger">The executor's logger.</param>
    public StoredRunsAtStart(IPipelineRunRequestStore requests, IPipelineRunHolds holds, IServiceScopeFactory scopes, ISlotRole role, ILogger logger)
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
    public async Task<IGenericResult<IReadOnlyList<PipelineExecutionRequest>>> TakeUp(CancellationToken stoppingToken = default)
    {
        var mayRun = _role.BackgroundWorkMayRun();
        if (mayRun.IsFailure)
        {
            PipelineRunRecoveryLog.RoleUnknownTakesUpNoStoredRun(_logger);
            return GenericResult<IReadOnlyList<PipelineExecutionRequest>>.Success([]);
        }

        if (mayRun.Value is not true)
        {
            PipelineRunRecoveryLog.StandbyTakesUpNoStoredRun(_logger);
            return GenericResult<IReadOnlyList<PipelineExecutionRequest>>.Success([]);
        }

        var recovery = await _requests.Recover(stoppingToken).ConfigureAwait(false);
        if (recovery.IsFailure || recovery.Value is null)
        {
            return GenericResult<IReadOnlyList<PipelineExecutionRequest>>.Failure(
                [PipelineRunRecoveryLog.RecoveryFailed(_logger, recovery.CurrentMessage), .. recovery.Messages]);
        }

        PipelineRunRecoveryLog.RunsRecovered(
            _logger, recovery.Value.Requests.Count, recovery.Value.Requests.Count(request => request.HeldUntil is not null), recovery.Value.Approvals.Count,
            recovery.Value.WithoutRequest);
        if (recovery.Value.Interrupted.Count > 0)
        {
            PipelineRunRecoveryLog.RunsWereRunning(_logger, recovery.Value.Interrupted.Count);
        }

        foreach (var approval in recovery.Value.Approvals)
        {
            if (_holds.Hold(approval))
            {
                PipelineRunRecoveryLog.ApprovalWaitsAgain(_logger, approval.ExecutionId, approval.PipelineName);
            }
        }

        foreach (var request in recovery.Value.Requests)
        {
            PipelineRunRecoveryLog.RunTakenUp(
                _logger, request.ExecutionId, request.PipelineName, request.HeldUntil is { } until ? "held until " + until.ToString("O", CultureInfo.InvariantCulture) : "waiting for its turn");
        }

        _cutOff = recovery.Value.Interrupted;
        return GenericResult<IReadOnlyList<PipelineExecutionRequest>>.Success([.. await StartCutOffRuns(stoppingToken).ConfigureAwait(false), .. recovery.Value.Requests]);
    }

    /// <summary>Gets whether cut-off runs wait for their restart limit to be read.</summary>
    public bool HasCutOffRunsLeft => _cutOff.Count > 0;

    /// <summary>Looks again at the cut-off runs whose restart limit could not be read (FDW-10818), on the live copy only.</summary>
    /// <param name="stoppingToken">The host's stopping token.</param>
    /// <returns>The runs to start.</returns>
    public async Task<IReadOnlyList<PipelineExecutionRequest>> LookAgain(CancellationToken stoppingToken = default)
    {
        var mayRun = _role.BackgroundWorkMayRun();
        if (mayRun is { IsSuccess: true, Value: true })
        {
            return await StartCutOffRuns(stoppingToken).ConfigureAwait(false);
        }

        if (mayRun.IsFailure)
        {
            SlotRoleLog.PassSkippedRoleUnknown(_logger, nameof(StoredRunsAtStart));
        }
        else
        {
            SlotRoleLog.PassSkippedStandby(_logger, nameof(StoredRunsAtStart));
        }

        return [];
    }

    // The runs stay for the next pass while their limit cannot be read.
    private async Task<IReadOnlyList<PipelineExecutionRequest>> StartCutOffRuns(CancellationToken stoppingToken)
    {
        var again = await new PipelineCutOffRuns(_requests, _scopes, _logger).StartAgain(_cutOff, stoppingToken).ConfigureAwait(false);
        if (again.IsFailure || again.Value is not { } started)
        {
            return [];
        }

        _cutOff = [];
        return started;
    }
}

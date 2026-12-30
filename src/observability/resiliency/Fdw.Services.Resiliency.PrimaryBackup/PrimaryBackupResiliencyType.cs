using Fdw.Configuration;
using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Resiliency;
using Fdw.Services.Resiliency.Abstractions;
using Fdw.Services.Resiliency.Logging;
using Fdw.Services.Scheduling.Clients.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Resiliency.PrimaryBackup;

/// <summary>
/// PrimaryBackup resiliency strategy. On primary source failure:
/// 1. Activates the configured backup data set.
/// 2. Re-runs the stage (backup routing is signaled via extended context).
/// 3. Triggers the refresh schedule to re-sync primary when it recovers.
/// </summary>
/// <remarks>
/// This TypeOption requires an <see cref="IScheduleClient"/> to trigger the refresh schedule.
/// The client is provided via the <see cref="IPrimaryBackupResiliencyContext"/> extended context.
/// </remarks>
[TypeOption(typeof(ResiliencyTypes), "PrimaryBackup")]
public sealed class PrimaryBackupResiliencyType : ResiliencyTypeBase
{
    /// <summary>Initializes a new instance of <see cref="PrimaryBackupResiliencyType"/>.</summary>
    public PrimaryBackupResiliencyType()
        : base(
            name: "PrimaryBackup",
            displayName: "Primary/Backup",
            description: "On primary failure, route to backup data set and schedule refresh.")
    {
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Why: Primary failure triggers backup activation. The executor wraps <paramref name="runStage"/>
    /// to switch the SourceDataSetId in the execution context before the second attempt.
    /// The schedule trigger uses <see cref="IScheduleClient"/> obtained from the DI root
    /// via the extended context (cast to <see cref="IPrimaryBackupResiliencyContext"/>).
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result> Execute(
        Func<CancellationToken, Task<Result>> runStage,
        IGenericConfiguration config,
        IResiliencyExecutionContext ctx,
        CancellationToken cancellationToken)
    {
        if (config is not PrimaryBackupResiliencyConfiguration pbConfig)
        {
            return Failure.From(PrimaryBackupLog<PrimaryBackupResiliencyType>.WrongConfigurationType(NullLogger<PrimaryBackupResiliencyType>.Instance, config.GetType().Name));
        }

        if (ctx is not IPrimaryBackupResiliencyContext pbCtx)
        {
            return Failure.From(PrimaryBackupLog<PrimaryBackupResiliencyType>.WrongContextType(NullLogger<PrimaryBackupResiliencyType>.Instance, ctx.ExecutionId, ctx.GetType().Name));
        }

        // Attempt 1: run with primary source.
        var primaryResult = await runStage(cancellationToken).ConfigureAwait(false);
        if (primaryResult.IsSuccess)
            return primaryResult;

        // Only a failure of the primary turns to the backup, read by its status (FDW-6065): a stage that was cancelled is not a failure, so it passes up whole
        // and the backup is not run. IsFailure cannot tell it apart until FDW-6067.
        if (!primaryResult.IsFailure)
            return primaryResult;

        // Primary failed — signal backup activation to the run delegate via context.
        pbCtx.ActivateBackup(pbConfig.BackupDataSetId);
        ResiliencyLog<PrimaryBackupResiliencyType>.BackupSourceActivated(pbCtx.Logger.ForOwner<PrimaryBackupResiliencyType>(), ctx.ExecutionId, pbConfig.BackupDataSetId);

        // Attempt 2: re-run stage with backup source active in context.
        var backupResult = await runStage(cancellationToken).ConfigureAwait(false);

        if (backupResult.IsFailure)
        {
            ResiliencyLog<PrimaryBackupResiliencyType>.AttemptFailed(
                pbCtx.Logger.ForOwner<PrimaryBackupResiliencyType>(),
                ctx.ExecutionId,
                2,
                backupResult.FailureReason().Message);
        }

        // Schedule the refresh pipeline to re-sync primary, regardless of backup result.
        var scheduleResult = await pbCtx.ScheduleClient.ToggleSchedule(
                pbConfig.RefreshScheduleId.ToString("N"), cancellationToken)
            .ConfigureAwait(false);

        // The stage has run on the backup, and its result is the answer whether or not the refresh is scheduled.
        scheduleResult.LogAndEnd(reason => PrimaryBackupLog<PrimaryBackupResiliencyType>.ScheduleToggleFailed(
            pbCtx.Logger.ForOwner<PrimaryBackupResiliencyType>(),
            ctx.ExecutionId,
            pbConfig.RefreshScheduleId,
            reason.Message));

        return backupResult;
    }
}

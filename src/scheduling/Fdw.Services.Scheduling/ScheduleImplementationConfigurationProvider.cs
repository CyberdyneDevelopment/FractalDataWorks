using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Services.Scheduling.Data;
using Fdw.Services.Scheduling.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using CmdBuilders = Fdw.Commands.Data.Extensions;
using Fdw.Operations.Abstractions.Policies;

namespace Fdw.Services.Scheduling;

/// <summary>
/// Supplies the Schedule implementation's own configuration, records a fire on the schedule's current row (FDW-4598), counts the fires in a row that failed and reports the count to the evaluations that
/// judge the schedule, and pauses the schedule an evaluation's rule fired on (FDW-6144).
/// </summary>
public sealed class ScheduleImplementationConfigurationProvider
    : ImplementationProviderBase<ScheduleImplementationConfiguration, IScheduleImplementationConfiguration>,
      IScheduleRunRecorder,
      ISchedulePauser
{
    private readonly IConfigurationGatewayProvider _gateways;
    private readonly IScheduleFailureReporter _failures;
    private readonly TimeProvider _time;
    private readonly ILogger<ScheduleImplementationConfigurationProvider> _logger;

    /// <summary>Initializes a new instance of the <see cref="ScheduleImplementationConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The store this provider's rows live in -- passed by its registration.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="failures">Reports a schedule's count of failed fires to the evaluations that judge it.</param>
    /// <param name="time">The clock a pause is stamped with.</param>
    public ScheduleImplementationConfigurationProvider(
        ILogger<ScheduleImplementationConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName,
        IScheduleFailureReporter failures,
        TimeProvider time)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
        _gateways = gatewayProvider;
        _failures = failures;
        _time = time;
        _logger = logger ?? NullLogger<ScheduleImplementationConfigurationProvider>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> RecordRun(
        IScheduleImplementationConfiguration schedule, DateTimeOffset scheduledAt, DateTimeOffset lastRunTime, DateTimeOffset? nextRunTime, string lastRunStatus, bool fireFailed,
        CancellationToken cancellationToken = default)
    {
        var scheduleId = schedule.Id;
        var found = _gateways.Get(DataStoreName);
        if (found.IsCancelled)
        {
            return found.WithoutValue();
        }

        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } gateway)
        {
            return found.Caused(ScheduleRunRecordLog<ScheduleImplementationConfigurationProvider>.StoreUnavailable(_logger, scheduleId, found.CurrentMessage ?? string.Empty)).PassUp();
        }

        // The count is the one value the evaluations judge, and it is this fire's to change: a fire that failed adds one to what the schedule holds, any other fire starts the count again.
        var consecutiveFailures = fireFailed ? schedule.ConsecutiveFailures + 1 : 0;

        var update = CmdBuilders.Update.In<ScheduleUpdateRecord>(ContainerName)
            .DataStore(DataStoreName)
            .Path(PathName)
            .Where("Id", scheduleId)
            .Where("IsCurrent", true)
            .Where("IsDeleted", false)
            .SeekingRows()
            .Value(new ScheduleUpdateRecord { LastRunTime = lastRunTime, NextRunTime = nextRunTime, LastRunStatus = lastRunStatus, ConsecutiveFailures = consecutiveFailures });
        var updated = await gateway.Execute<int>(update.Command, update.Target, cancellationToken).ConfigureAwait(false);
        if (!updated.HasSucceeded(out var updatedValue))
        {
            return updated.PassUp();
        }

        // The cached reads of the container hold the old run fields until they are told otherwise.
        gateway.InvalidateCachedResults(update.Target);
        if (updatedValue == 0)
        {
            return Failure.From(ScheduleRunRecordLog<ScheduleImplementationConfigurationProvider>.NoRowRecorded(_logger, scheduleId));
        }

        if (updatedValue != 1)
        {
            return Failure.From(ScheduleRunRecordLog<ScheduleImplementationConfigurationProvider>.RowsRecordedMany(_logger, scheduleId, updatedValue));
        }

        ScheduleRunRecordLog<ScheduleImplementationConfigurationProvider>.Recorded(_logger, scheduleId, lastRunStatus, nextRunTime);
        return await _failures.Report(
            new ScheduleFireReport(scheduleId, schedule.Name, schedule.TenantId, scheduledAt, lastRunTime, !fireFailed, consecutiveFailures), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Pause(PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken = default)
    {
        // Why the subject and nothing else: the firing's subject is the schedule the rule fired on, whichever evaluation held the rule, so the schedule paused is exactly the one whose fires failed.
        if (firing.Subject.Kind is not ScheduleEvaluationSubjectKind)
        {
            return Failure.From(ScheduleFailureLog<ScheduleImplementationConfigurationProvider>.SubjectNotSchedule(_logger, firing.EvaluationName, firing.Subject.Kind.Name, firing.Subject.Name));
        }

        var scheduleId = firing.Subject.SubjectId;
        var found = _gateways.Get(DataStoreName);
        if (found.IsCancelled)
        {
            return found.WithoutValue();
        }

        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } gateway)
        {
            return found.Caused(ScheduleRunRecordLog<ScheduleImplementationConfigurationProvider>.StoreUnavailable(_logger, scheduleId, found.CurrentMessage ?? string.Empty)).PassUp();
        }

        var update = CmdBuilders.Update.In<SchedulePauseRecord>(ContainerName)
            .DataStore(DataStoreName)
            .Path(PathName)
            .Where("Id", scheduleId)
            .Where("IsCurrent", true)
            .Where("IsDeleted", false)
            .SeekingRows()
            .Value(new SchedulePauseRecord { IsEnabled = false, PausedAt = _time.GetUtcNow(), PausedReason = firing.Reason });
        var updated = await gateway.Execute<int>(update.Command, update.Target, cancellationToken).ConfigureAwait(false);
        if (updated.IsCancelled)
        {
            return updated.WithoutValue();
        }

        if (!updated.HasSucceeded(out var updatedValue))
        {
            return updated.Caused(ScheduleFailureLog<ScheduleImplementationConfigurationProvider>.PauseNotWritten(_logger, scheduleId, updated.CurrentMessage)).PassUp();
        }

        gateway.InvalidateCachedResults(update.Target);
        if (updatedValue != 1)
        {
            return Failure.From(ScheduleFailureLog<ScheduleImplementationConfigurationProvider>.NotFoundToPause(_logger, scheduleId, $"{updatedValue} rows were changed"));
        }

        ScheduleFailureLog<ScheduleImplementationConfigurationProvider>.SchedulePaused(_logger, scheduleId, firing.Reason);
        return Result.Succeeded();
    }
}

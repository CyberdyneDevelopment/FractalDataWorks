using System;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Resiliency.PrimaryBackup;
using Fdw.Services.Resiliency.RetryNotify;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Resiliency.Tests;

/// <summary>
/// A cancelled stage is not a failure (FDW-6065): RetryNotify does not retry it and PrimaryBackup does not turn to the backup for it; each passes it up as
/// cancelled. Before, both decided on IsFailure, which is still !IsSuccess until FDW-6067, so a cancelled stage was retried and run again on the backup.
/// </summary>
public sealed class CancelledStageIsNotRetriedTests
{
    private static Result Cancelled() => Fdw.Results.Cancelled.From(new GenericMessage("the stage was cancelled"));

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task RetryNotifyRunsACancelledStageOnceAndPassesItUpCancelled()
    {
        var config = new RetryNotifyResiliencyConfiguration
        {
            Name = "Notify",
            Implementation = "RetryNotify",
            MaxRetries = 3,
            BackoffKind = "Fixed",
            BaseDelayMs = 1,
            MaxDelayMs = 5,
        };
        var ctx = new Mock<IRetryNotifyResiliencyContext>(MockBehavior.Strict);
        ctx.SetupGet(c => c.ExecutionId).Returns(Guid.NewGuid());
        ctx.SetupGet(c => c.StageId).Returns(Guid.NewGuid());
        ctx.SetupGet(c => c.AttemptNumber).Returns(1);
        ctx.SetupGet(c => c.Logger).Returns(NullLogger.Instance);
        var calls = 0;

        var result = await new RetryNotifyResiliencyType().Execute(
            _ =>
            {
                calls++;
                return Task.FromResult(Cancelled());
            },
            config,
            ctx.Object,
            TestContext.Current.CancellationToken);

        result.IsCancelled.ShouldBeTrue(result.CurrentMessage);
        calls.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "CoreFramework")]
    public async Task PrimaryBackupDoesNotTurnToTheBackupForACancelledStage()
    {
        var config = new PrimaryBackupResiliencyConfiguration
        {
            Name = "Backup",
            Implementation = "PrimaryBackup",
            BackupDataSetId = Guid.NewGuid(),
            RefreshScheduleId = Guid.NewGuid(),
        };

        // Strict: activating the backup or toggling the refresh schedule would throw.
        var ctx = new Mock<IPrimaryBackupResiliencyContext>(MockBehavior.Strict);
        ctx.SetupGet(c => c.ExecutionId).Returns(Guid.NewGuid());
        ctx.SetupGet(c => c.StageId).Returns(Guid.NewGuid());
        ctx.SetupGet(c => c.Logger).Returns(NullLogger.Instance);
        var calls = 0;

        var result = await new PrimaryBackupResiliencyType().Execute(
            _ =>
            {
                calls++;
                return Task.FromResult(Cancelled());
            },
            config,
            ctx.Object,
            TestContext.Current.CancellationToken);

        result.IsCancelled.ShouldBeTrue(result.CurrentMessage);
        calls.ShouldBe(1);
        ctx.Verify(c => c.ActivateBackup(It.IsAny<Guid>()), Times.Never);
    }
}

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Projects.Abstractions;
using Fdw.Services.Pipelines.Notifications;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>
/// A run that is stopped hands whoever waits on it how it ended (FDW-6065): a person's cancel and a threshold stop both end the run Cancelled, so the waiter is
/// told it was cancelled; a run that passed its time limit failed. Before, every stopped run was signaled as a bare "false", the same as a failure.
/// </summary>
public sealed class PipelineRunEndSignalTests
{
    private static readonly Guid Run = Guid.Parse("66666666-0000-0000-0000-000000000006");

    private static async Task<Result> Stop(string resultCode)
    {
        // The run's records cannot be read or closed here: the stop logs that and goes on, so only what it signals is looked at.
        var tracker = new Mock<IExecutionTracker>();
        tracker.Setup(t => t.GetItem(Run, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("no record")));
        tracker.Setup(t => t.GetChildren(Run, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("no records")));
        var signaler = new Mock<IExecutionCompletionSignaler>(MockBehavior.Strict);
        Result? signaled = null;
        signaler.Setup(s => s.Signal(Run, It.IsAny<Result>())).Callback<Guid, Result>((_, outcome) => signaled = outcome);
        var request = new PipelineExecutionRequest
        {
            ExecutionId = Run,
            PipelineId = Guid.NewGuid(),
            PipelineName = "Consolidate",
            TriggerSource = "Step:run child",
            RunRoles = [],
        };

        await using var services = new ServiceCollection()
            .AddSingleton(tracker.Object).AddSingleton(Mock.Of<IExecutionItemTransactions>()).AddSingleton(new PipelineRunControl()).AddSingleton(Mock.Of<IEffectiveSettingsProvider>())
            .AddSingleton(new Mock<IDataGatewayProvider> { DefaultValue = DefaultValue.Mock }.Object).AddSingleton(Mock.Of<IPipelineStatusBroadcaster>())
            .BuildServiceProvider();
        await PipelineRequestProcessor.HandleCancellation(
            services,
            new StatedPipelineRuns(),
            request,
            null,
            PipelineRunOutcomes.ByName(resultCode),
            "stopped by the test",
            signaler.Object,
            NullLogger<PipelineRunEndSignalTests>.Instance);

        return signaled.ShouldNotBeNull();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    [InlineData("Cancelled")]
    [InlineData("EvaluationStopped")]
    public async Task ARunThatEndsCancelledIsSignaledAsCancelled(string resultCode)
    {
        var signaled = await Stop(resultCode);

        signaled.IsCancelled.ShouldBeTrue(signaled.CurrentMessage);
        signaled.IsFailure.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public void ARunTheHostsStopInterruptedIsATransientFailureAWaitingEndpointAnswers503()
    {
        // FDW-6065: InterruptRun signaled a bare false; a waiting on-request endpoint is now told of a transient failure, which the mapper answers 503.
        Result interrupted = Failure.From(PipelineRunControlLog<PipelineRunEndSignalTests>.RunInterruptedForWaiter(NullLogger<PipelineRunEndSignalTests>.Instance, Run, "Consolidate"));

        interrupted.IsCancelled.ShouldBeFalse();
        var category = FailureCategory.Of(interrupted).ShouldNotBeNull();
        category.Name.ShouldBe("Transient");
        category.HttpStatus.ShouldBe(503);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task ARunThatPassedItsTimeLimitIsSignaledAsAFailure()
    {
        var signaled = await Stop("TimedOut");

        signaled.IsFailure.ShouldBeTrue();
        signaled.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("PIPELINERUN-70805");
    }
}

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Buffering;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Tests.Bindings;
using Fdw.Tests.Shared;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Etl.Tests.Tracking;

/// <summary>
/// A pass of tracking writes held together (FDW-9639) that meets a connection switched off after the run began (FDW-3951): the real reporter over the real
/// tracker over the operational store in memory. The held write is refused whole, the reporter writes the records one at a time, each of those is refused
/// too, and nothing of the pass is written.
/// </summary>
public sealed class HeldTrackingPassOnASwitchedOffConnectionTests
{
    private static readonly Guid Tenant = Guid.Parse("33333333-3333-3333-3333-333333333334");
    private static readonly Guid Pipeline = Guid.Parse("44444444-4444-4444-4444-444444444445");
    private static readonly DateTimeOffset Ended = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task AHeldPassThatMeetsASwitchedOffConnectionWritesNothingOfIt()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = new ExecutionItemMemoryStore();
        var run = store.Add("run", Tenant);
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(new TenantRunAuthenticationContext(Pipeline, "run", Tenant, ["etl-runner"], []));
        var tracker = new ExecutionTrackingService(store.Gateways, NullLoggerFactory.Instance, accessor.Object, new ExecutionReachStore().Scopes(accessor.Object), "OpsDb", 3);
        var log = new FlowReportLog();
        using var writer = new BufferedFlowReporter(
            new ExecutionFlowReporter(tracker, run.Id, Tenant, log.ForOwner<GraphPipeline>()),
            new BufferedWriterOptions(FullQueueRules.Wait, 100, TimeSpan.FromSeconds(30)),
            log.ForOwner<BufferedFlowReporter>());

        // The generated writer implements the reporter explicitly, so the run's calls go through the interface, as GraphPipeline's do.
        IFlowReporter reporter = writer;

        var stage = Guid.CreateVersion7();
        await reporter.StepStarting(stage, "work", null, ct);
        await writer.Flushed(ct);
        store.Items.Count.ShouldBe(2, string.Join(" | ", log.Lines.Select(line => line.Text)));
        var items = store.Items.Count;
        var events = store.Events.Count;
        var states = store.WrittenStates.Count;
        var others = store.OtherWrites.Count;

        // The writer takes the first record alone and waits in its write; the connection is switched off while it waits, and the rest queue behind it.
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting = store.PauseNextWrite(release.Task);
        var first = reporter.DestinationCommitted(stage, new DestinationCommit("dst", 100, false, false, true), ct);
        await waiting.WaitAsync(TimeSpan.FromSeconds(10), ct);
        store.SwitchedOff = new GenericMessage("ConnectionDisabled: the operational connection is switched off");

        var a = Guid.CreateVersion7();
        var b = Guid.CreateVersion7();
        var queued = new[]
        {
            reporter.StepStarting(a, "a", null, ct),
            reporter.StepStarting(b, "b", a, ct),
            reporter.StepFinished(b, Result.Succeeded(), Ended, ct),
            reporter.StepFinished(a, Result.Succeeded(), Ended, ct),
            reporter.StepFinished(stage, Result.Succeeded(), Ended, ct),
        };
        release.SetResult();
        await Task.WhenAll([first, .. queued]);
        await writer.Flushed(ct);

        log.Of(20975).ShouldHaveSingleItem("the held pass was refused whole and written one record at a time");
        store.Items.Count.ShouldBe(items, "no step of the pass was created");
        store.Events.Count.ShouldBe(events, "no event of the pass was recorded");
        store.WrittenStates.Count.ShouldBe(states, "no step of the pass was ended");
        store.OtherWrites.Count.ShouldBe(others);
    }
}

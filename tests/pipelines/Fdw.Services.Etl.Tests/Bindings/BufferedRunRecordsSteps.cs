using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Buffering;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Etl.Projects.Abstractions;
using Fdw.Services.Etl.Projects.Execution;
using Fdw.Services.Pipelines.Hubs;
using Fdw.Services.Pipelines.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Xunit;
using Fdw.Services.Hosts.Abstractions;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of BufferedRunRecords.feature (FDW-9639): the writers of a run's records, its failure report and an orchestration run's node records, registered
/// in the run's scope as the host registers them, over <see cref="RecordLedger"/>.
/// </summary>
[Binding]
internal sealed class BufferedRunRecordsSteps : IDisposable
{
    private static readonly Guid Run = Guid.Parse("96390000-0000-0000-0000-000000000001");
    private static readonly Guid Child = Guid.Parse("96390000-0000-0000-0000-000000000002");
    private static readonly Guid Pipeline = Guid.Parse("96390000-0000-0000-0000-000000000003");
    private static readonly Guid Tenant = Guid.Parse("96390000-0000-0000-0000-0000000000aa");
    private static readonly BufferedWriterOptions Options = new(FullQueueRules.Wait, 16, TimeSpan.FromSeconds(10));

    private readonly ServiceCollection _services = new();
    private readonly RecordLedger _ledger = new();
    private ServiceProvider? _host;
    private AsyncServiceScope? _scope;

    [Given("a run's records writer in the run's scope")]
    public void ARunsRecordsWriter()
    {
        _services.AddScoped(_ => _ledger.Tracker.Object);
        _services.AddScoped(_ => new Mock<IDataGatewayProvider> { DefaultValue = DefaultValue.Mock }.Object);
        _services.AddSingleton<IHostPipelineRuns>(new StatedPipelineRuns());
        _services.AddScoped(provider => new PipelineFailureReporter(
            Configurations(), provider.GetRequiredService<IExecutionTracker>(), Mock.Of<IEvaluations<PipelineRun>>(), TimeProvider.System));
        PipelineExecutionRegistration.RegisterRunRecords(_services, Options, Options);
    }

    [Given("an orchestration run's node records writer in the run's scope")]
    public void AnOrchestrationsNodeRecordsWriter()
    {
        _ledger.Names[Run] = "root";
        _ledger.Names[Child] = "child";
        _services.AddScoped(_ => _ledger.Tracker.Object);
        BufferedOrchestrationNodeRecords.Register(_services, BufferScopes.Run, Options, provider => new OrchestrationNodeRecords(provider.GetRequiredService<IExecutionTracker>()));
    }

    [When("the run records that it is running, that it failed, and that it ended failed")]
    public async Task TheRunRecords()
    {
        var records = Scope.GetRequiredService<IPipelineRunRecords>();
        var failed = EtlLog<BufferedRunRecordsSteps>.ExecutionExceptionInBackground(NullLogger<BufferedRunRecordsSteps>.Instance, new InvalidOperationException("the step threw"), "Chat", Run);
        await records.Running(Run, DateTimeOffset.UtcNow, false, TestContext.Current.CancellationToken);
        await records.FailureKind(Run, Failure.From(failed), TestContext.Current.CancellationToken);
        await records.Ended(new PipelineRunEnd(Run, false, "Exception", "the step threw", 0, 0, 0, 0, DateTimeOffset.UtcNow), TestContext.Current.CancellationToken);
    }

    [When("a run given the parameter {string} starts")]
    public async Task ARunGivenAParameterStarts(string parameter)
    {
        var given = new System.Collections.Generic.Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["parameters"] = new[] { new System.Collections.Generic.Dictionary<string, object?>(StringComparer.Ordinal) { ["name"] = parameter, ["given"] = true } },
        };
        var request = new Fdw.Services.Etl.Abstractions.Execution.PipelineExecutionRequest
        {
            ExecutionId = Run, PipelineId = Guid.CreateVersion7(), PipelineName = "Chat", TriggerSource = "Api", RunRoles = [], TenantId = Tenant, GivenParameters = given,
        };
        await PipelineRequestProcessor.GivenAndRunning(
            Scope.GetRequiredService<IPipelineRunRecords>(), new Mock<IPipelineStatusBroadcaster>().Object, request, null, TestContext.Current.CancellationToken);
    }

    [When("the run ends failed with the code {string} and the message {string}")]
    public async Task TheRunEnds(string code, string message)
    {
        var broadcaster = new Mock<IPipelineStatusBroadcaster>();
        broadcaster.Setup(b => b.BroadcastCompletion(It.IsAny<PipelineExecutionComplete>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .Callback(() => _ledger.Note("broadcast"))
            .Returns(Task.CompletedTask);
        var signaler = new Mock<IExecutionCompletionSignaler>();
        // Why the end of the message: the waiter is told the run's own failure (RunEndedFailedForWaiter), whose text ends with the reason the run ended.
        signaler.Setup(s => s.Signal(Run, It.Is<Result>(outcome => outcome.IsFailure && outcome.CurrentMessage != null && outcome.CurrentMessage.EndsWith(": " + message, StringComparison.Ordinal))))
            .Callback(() => _ledger.Note("signal"));
        var recording = new RunRecording(
            Scope.GetRequiredService<IExecutionTracker>(), Scope.GetRequiredService<IPipelineRunRecords>(), Scope.GetRequiredService<BufferedRunWriters>());

        await PipelineRequestProcessor.CompleteWithMetrics(
            recording, broadcaster.Object, signaler.Object, NullLogger<PipelineRequestProcessor>.Instance, Run, "Chat", null, false, code, message, 0, 0, 0, 0);
    }

    [When("the run's failure report is queued and the run's scope drains its writers")]
    public async Task TheReportIsQueued()
    {
        await Scope.GetRequiredService<IPipelineFailureReports>().Report(Pipeline, "Chat", Run, Tenant, null, TestContext.Current.CancellationToken);
        await TheScopeDrains();
    }

    [When("the orchestration records its root running, a child running, the child ended and the root ended")]
    public async Task TheOrchestrationRecords()
    {
        var records = Scope.GetRequiredService<IOrchestrationNodeRecords>();
        await records.RootRunning(Run, TestContext.Current.CancellationToken);
        await records.ChildRunning(Child, TestContext.Current.CancellationToken);
        await records.ChildEnded(Child, Result.Succeeded(), TestContext.Current.CancellationToken);
        await records.RootEnded(Run, Result.Succeeded(), TestContext.Current.CancellationToken);
    }

    [When("the run's scope drains its writers")]
    public async Task TheScopeDrains() => Assert.Equal(0, await Scope.GetRequiredService<BufferedRunWriters>().Drain(TestContext.Current.CancellationToken));

    [Then("what the run wrote was, in order, {string}")]
    public void WrittenInOrder(string written) => Assert.Equal(RecordLedger.List(written), _ledger.Written);

    [Then("a reader of the run in the same scope sees it ended {string}")]
    public async Task AReaderSeesItEnded(string state)
    {
        var read = await Scope.GetRequiredService<IExecutionTracker>().GetItem(Run, TestContext.Current.CancellationToken);
        Assert.True(read.IsSuccess);
        Assert.Equal(state, Assert.IsAssignableFrom<IExecutionItem>(read.ShouldHaveSucceeded()).State.Name);
    }

    [Then("a reader of the run in the same scope sees that it was given the parameter {string}")]
    public async Task AReaderSeesTheParameter(string parameter)
    {
        var read = await Scope.GetRequiredService<IExecutionTracker>().GetEvents(Run, TestContext.Current.CancellationToken);
        var given = Assert.Single(Assert.IsAssignableFrom<System.Collections.Generic.IReadOnlyList<IExecutionEvent>>(read.ShouldHaveSucceeded()));
        Assert.Equal(RunParameterEntries.EventType, given.EventType);
        var entry = Assert.Single(Assert.IsAssignableFrom<System.Collections.Generic.IEnumerable<System.Collections.Generic.IReadOnlyDictionary<string, object?>>>(
            Assert.IsAssignableFrom<System.Collections.Generic.IReadOnlyDictionary<string, object?>>(given.Data)["parameters"]));
        Assert.Equal<object?>(parameter, entry["name"]);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_scope is { } scope)
        {
            scope.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        _host?.Dispose();
    }

    private IServiceProvider Scope
    {
        get
        {
            _host ??= _services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
            _scope ??= _host.CreateAsyncScope();
            return _scope.Value.ServiceProvider;
        }
    }

    // The pipeline the failure report reads first: the read is noted in the ledger, and the pipeline is not enabled, so the report judges nothing further.
    private IPipelineFailureConfigurations Configurations()
    {
        var configurations = new Mock<IPipelineFailureConfigurations>();
        configurations.Setup(c => c.Read(Pipeline, It.IsAny<CancellationToken>()))
            .Callback(() => _ledger.Note("report read"))
            .ReturnsAsync(Result<Fdw.Services.Etl.Graphs.GraphPipelineConfiguration?>.NoValue());
        return configurations.Object;
    }
}

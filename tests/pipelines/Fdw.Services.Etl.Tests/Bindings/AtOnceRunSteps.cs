using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Tests.Execution;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Pipelines.Notifications;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Xunit;
using Fdw.Services.Hosts;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of AtOnceRuns.feature: the real <see cref="AtOnceRunner"/>, run control and at-once run set over a mocked tracker, gateway and settings,
/// with <see cref="HeldRunCode"/> standing in for the shared run code (FDW-6141, FDW-6701). They replace the xUnit cases this project held for the
/// runner (FDW-9523), each checking what its case checked.
/// </summary>
[Binding]
internal sealed class AtOnceRunSteps : IDisposable
{
    private static readonly Guid Tenant = Guid.Parse("22222222-0000-0000-0000-000000000002");
    private static readonly Guid Person = Guid.Parse("55555555-0000-0000-0000-000000000005");
    private static readonly Guid Opened = Guid.Parse("33333333-0000-0000-0000-000000000003");
    private static readonly Guid PipelineIdentity = Guid.Parse("44444444-0000-0000-0000-000000000004");
    private static readonly Guid ChildIdentity = Guid.Parse("66666666-0000-0000-0000-000000000006");
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly Mock<IExecutionTracker> _tracker = new();
    private readonly Mock<IDataGateway> _gateway = new();
    private readonly Mock<IDataGatewayProvider> _gateways = new();
    private readonly Mock<IPipelineStatusBroadcaster> _broadcaster = new();
    private readonly Mock<IEffectiveSettingsProvider> _settings = new() { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
    private readonly List<IDataCommand> _written = [];
    private readonly HeldRunCode _code = new();
    private readonly PipelineRunControl _control = new();
    private readonly PipelineAtOnceRuns _runs = new();
    private GraphPipelineConfiguration? _pipeline;
    private PipelineRunTimeAndStepLimits? _parent;
    private IGenericResult<Guid>? _started;
    private HeldRunCall? _call;
    private IGenericResult? _stop;

    // The operational connection is one static that many test classes set. The feature is tagged nonparallelizable, and the value the scenario found
    // is given back after it, as StartUnderAGlobalRunSteps does.
    private string? _store;
    private bool _carriesOutRuns = true;

    public AtOnceRunSteps()
    {
        var state = new Mock<IExecutionStateType>();
        state.SetupGet(s => s.Name).Returns("Created");
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.Id).Returns(Opened);
        item.SetupGet(i => i.State).Returns(state.Object);
        _tracker
            .Setup(t => t.CreateItem(
                It.IsAny<IExecutionItemType>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<DateTimeOffset?>(), It.IsAny<Guid?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IExecutionItem>.Success(item.Object));
        _tracker
            .Setup(t => t.Complete(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());
        _gateways.Setup(g => g.ByName("Main")).Returns(_gateway.Object);
        _gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, _, _) => _written.Add(command))
            .ReturnsAsync(GenericResult<int>.Success(1));
        _broadcaster
            .Setup(b => b.BroadcastStatusChange(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        _settings.Setup(s => s.Read<int>(SettingDefinitions.MaxPipelineChainDepth, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<StatedSetting<int>>.Success(StatedSetting<int>.Of(10)));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _code.Release();
        _code.Dispose();
        _runs.Dispose();
    }

    [Given("the at-once runner's host keeps its runs in the operational store {string}")]
    public void TheHostKeepsItsRunsIn(string store) => SetOperationalConnection(store);

    [Given("the at-once runner's host carries out no runs")]
    public void TheHostCarriesOutNoRuns() => _carriesOutRuns = false;

    [Given("the at-once runner's host states no operational store")]
    public void TheHostStatesNoOperationalStore() => SetOperationalConnection(null);

    [Given("the interactive ceilings in force are {int} seconds and {int} steps")]
    public void TheCeilingsInForceAre(int runSeconds, int steps)
    {
        Ceiling(SettingDefinitions.InteractiveMaxRunSecondsCeiling, runSeconds);
        Ceiling(SettingDefinitions.InteractiveMaxStepsCeiling, steps);
    }

    // A ceiling read as zero is one that is not set: the runner refuses the run and states the setting.
    [Given("the ceiling setting {string} is not set")]
    public void TheCeilingSettingIsNotSet(string setting) => Ceiling(setting, 0);

    [Given("the at-once pipeline {string} states a time limit of {int} seconds and a step limit of {int} steps")]
    public void ThePipelineStatesItsLimits(string name, int runSeconds, int steps) => _pipeline = new GraphPipelineConfiguration
    {
        Id = PipelineIdentity, Name = name, Implementation = "Interactive", MaxRunSeconds = runSeconds, MaxSteps = steps, ClaimKeyTemplate = "{{conversation}}",
        HalfDoneRule = "End",
    };

    [Given("the at-once pipeline states no time limit")]
    public void ThePipelineStatesNoTimeLimit() => _pipeline!.MaxRunSeconds = null;

    [Given("the at-once pipeline states no step limit")]
    public void ThePipelineStatesNoStepLimit() => _pipeline!.MaxSteps = null;

    [Given("the at-once pipeline is a child that states no limits of its own")]
    public void ThePipelineIsAChildWithNoLimits()
        => _pipeline = new GraphPipelineConfiguration { Id = ChildIdentity, Name = "Report", Implementation = "Graph" };

    [Given("the at-once pipeline is a child that states a time limit of {int} seconds and a step limit of {int} steps")]
    public void ThePipelineIsAChildWithLimits(int runSeconds, int steps)
        => _pipeline = new GraphPipelineConfiguration { Id = ChildIdentity, Name = "Report", Implementation = "Graph", MaxRunSeconds = runSeconds, MaxSteps = steps };

    [Given("the at-once run is started under a parent run with {int} seconds and {int} steps left")]
    public void TheRunIsStartedUnderAParent(int runSeconds, int steps)
        => _parent = PipelineRunTimeAndStepLimits.Start(DateTimeOffset.UtcNow, maxRunSeconds: runSeconds, maxSteps: steps);

    [When("the at-once runner starts the pipeline")]
    public Task StartsThePipeline() => Starts(Start(null, null));

    [When("the at-once runner starts the pipeline with a time limit of {int} seconds from its caller")]
    public Task StartsThePipelineWithATimeLimit(int seconds) => Starts(Start(seconds, null));

    [When("the at-once runner starts the pipeline, which its caller opened with the parameter {string} set to {string}")]
    public Task StartsTheOpenedPipeline(string parameter, string value)
        => Starts(Start(null, new PipelineStartOpened(Opened, new Dictionary<string, object?> { [parameter] = value })));

    [When("run control stops the at-once run")]
    public async Task RunControlStopsTheRun()
    {
        await TakenCall();
        _stop = _control.Cancel(_started!.Value);
    }

    [When("the at-once run ends")]
    public async Task TheRunEnds()
    {
        await TakenCall();
        _code.Release();
        await _runs.Drain(Patience, TestContext.Current.CancellationToken);
    }

    [Then("the at-once start is refused with the code {string}")]
    public void TheStartIsRefusedWith(string code)
    {
        Assert.True(_started!.IsFailure);
        Assert.Contains(code, _started.Messages.Select(message => message.Code));
    }

    [Then("the at-once refusal states {string}")]
    public void TheRefusalStates(string text) => Assert.Contains(text, Assert.IsType<string>(_started!.CurrentMessage), StringComparison.Ordinal);

    [Then("the at-once runner opened nothing and ran nothing")]
    public void OpenedNothingAndRanNothing()
    {
        OpenedNoExecution();
        Assert.Empty(_written);
        Assert.Empty(_code.Calls);
    }

    [Then("the at-once runner opened no execution")]
    public void OpenedNoExecution()
        => _tracker.Verify(t => t.CreateItem(
            It.IsAny<IExecutionItemType>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<DateTimeOffset?>(), It.IsAny<Guid?>(), It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()), Times.Never);

    [Then("the at-once runner wrote nothing")]
    public void WroteNothing() => Assert.Empty(_written);

    [Then("the at-once runner's run mode is {string}")]
    public void TheRunModeIs(string mode) => Assert.Equal(mode, Sut().RunMode.Name);

    [Then("the at-once start succeeds")]
    public void TheStartSucceeds() => Assert.True(_started!.IsSuccess, _started.CurrentMessage);

    [Then("the at-once start answers the execution it opened")]
    public void TheStartAnswersTheOpenedExecution()
    {
        Assert.True(_started!.IsSuccess, _started.CurrentMessage);
        Assert.Equal(Opened, _started.Value);
    }

    [Then("the run code is running the at-once run, which has not ended")]
    public async Task TheRunCodeIsRunningIt()
    {
        await TakenCall();
        Assert.False(_code.Finished, "the start answers while the run is still running");
    }

    [Then("the run code was given the opened execution of the pipeline {string} in its tenant, for its person, from the source {string}, with no refusal")]
    public async Task TheRunCodeWasGivenTheRun(string pipeline, string source)
    {
        var call = await TakenCall();
        Assert.Equal(Opened, call.Request.ExecutionId);
        Assert.Equal(PipelineIdentity, call.Request.PipelineId);
        Assert.Equal(pipeline, call.Request.PipelineName);
        Assert.Equal(Tenant, call.Request.TenantId);
        Assert.Equal(Person, call.Request.PersonId);
        Assert.Equal(source, call.Request.TriggerSource);
        Assert.Null(call.Refusal);
    }

    [Then("the at-once runner wrote one run row, for the opened execution, in the run mode {string}, for its person, on the host {string} and the slot {string}")]
    public void WroteOneRunRowFor(string mode, string host, string slot)
    {
        var row = RunRow();
        Assert.Equal(Opened, row.Id);
        Assert.Equal(mode, row.RunMode);
        Assert.Equal(Person, row.ActingPersonId);
        Assert.Equal(host, row.ExecutingHost);
        Assert.Equal(slot, row.ExecutingSlot);
    }

    [Then("the at-once runner wrote one run row, in the run mode {string}")]
    public void WroteOneRunRowIn(string mode) => Assert.Equal(mode, RunRow().RunMode);

    [Then("the run code was given a time limit of {int} seconds")]
    public async Task TheRunCodeWasGivenATimeLimit(int seconds) => Assert.Equal(seconds, (await TakenCall()).Request.TimeoutSeconds);

    [Then("the run code was given a step limit of {int} steps")]
    public async Task TheRunCodeWasGivenAStepLimit(int steps) => Assert.Equal(steps, (await TakenCall()).Request.MaxSteps);

    [Then("the run code was given the opened execution with the parameter {string} set to {string}")]
    public async Task TheRunCodeWasGivenTheParameter(string parameter, string value)
    {
        var call = await TakenCall();
        Assert.Equal(Opened, call.Request.ExecutionId);
        Assert.Equal(value, Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(call.Request.Parameters)[parameter]);
    }

    [Then("the stop is taken, and the at-once run and its token are cancelled")]
    public void TheStopIsTaken()
    {
        Assert.True(_stop!.IsSuccess);
        Assert.True(_call!.Run.IsCancelled);
        Assert.True(_call.Run.Token.IsCancellationRequested);
    }

    [Then("a stop of the at-once run is refused")]
    public void AStopIsRefused() => Assert.True(_control.Cancel(_started!.Value).IsFailure);

    [Then("the run code's limits end when the parent's do")]
    public async Task TheLimitsEndWhenTheParentsDo() => Assert.Equal(_parent!.Deadline, (await Limits()).Deadline);

    [Then("the run code's limits end before the parent's do")]
    public async Task TheLimitsEndBeforeTheParentsDo() => Assert.True((await Limits()).Deadline < _parent!.Deadline);

    [Then("the run code's limits take {int} steps")]
    public async Task TheLimitsTakeSteps(int steps)
    {
        var limits = await Limits();
        for (var step = 0; step < steps; step++)
            Assert.True(limits.TryTakeStep());
    }

    [Then("the run code's limits take no further step")]
    public async Task TheLimitsTakeNoFurtherStep() => Assert.False((await Limits()).TryTakeStep());

    [Then("the run code's limits have {int} steps left")]
    public async Task TheLimitsHaveStepsLeft(int steps) => Assert.Equal(steps, (await Limits()).StepsLeft);

    [Then("the parent run has {int} steps left")]
    public void TheParentHasStepsLeft(int steps) => Assert.Equal(steps, _parent!.StepsLeft);

    private void SetOperationalConnection(string? store) => _store = store;

    private void Ceiling(string setting, int value)
        => _settings.Setup(s => s.Read<int>(setting, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<StatedSetting<int>>.Success(StatedSetting<int>.Of(value)));

    private async Task Starts(PipelineStart start) => _started = await Sut().Start(start, _pipeline!, TestContext.Current.CancellationToken);

    // The run code's call, waited for once: every later step reads the same call.
    private async Task<HeldRunCall> TakenCall() => _call ??= await _code.NextCall(Patience);

    private async Task<PipelineRunTimeAndStepLimits> Limits()
    {
        var limits = (await TakenCall()).Request.Limits;
        Assert.NotNull(limits);
        return limits;
    }

    private EtlPipelineExecutionRecord RunRow() => Assert.Single(Assert.Single(_written.OfType<InsertCommand<EtlPipelineExecutionRecord>>()).Data);

    private AtOnceRunner Sut() => new(
        _tracker.Object, _gateways.Object, TestRunOrigins.Create("Reference.Api", "b"), _broadcaster.Object, _code, _control, _runs, _settings.Object,
        new HostPipelineRuns("Reference.Api", _store, carriesOutRuns: _carriesOutRuns, takesQueuedRuns: false), signaler: null, NullLogger<AtOnceRunner>.Instance);

    private PipelineStart Start(int? timeoutSeconds, PipelineStartOpened? opened) => new()
    {
        PipelineId = PipelineIdentity,
        TriggerSource = "Api",
        TenantId = Tenant,
        RunRoles = ["etl-runner"],
        Parameters = [],
        TimeoutSeconds = timeoutSeconds,
        AwaitCompletion = false,
        Opened = opened,
        PersonId = Person,
        ParentLimits = _parent,
    };
}

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Projects.Abstractions;
using Fdw.Services.Etl.Tests.Execution;
using Fdw.Services.Etl.Tests.Pipelines;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Notifications;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The state the steps of PipelineRunStarts.feature share: the real <see cref="PipelineRunStarter"/> over a mocked tracker, gateway, pipelines
/// provider, queue, broadcaster, settings, completion signaler and offers, and everything the starter wrote, queued and recorded (FDW-1381). The host's
/// pipeline runs are what its PipelineRuns row would state.
/// </summary>
internal sealed class RunStarterScenario
{
    /// <summary>The run that starts the run under test.</summary>
    public static readonly Guid Parent = Guid.Parse("11111111-0000-0000-0000-000000000001");

    /// <summary>The tenant of the run that starts it.</summary>
    public static readonly Guid Tenant = Guid.Parse("22222222-0000-0000-0000-000000000002");

    /// <summary>The run the tracker opens for the start.</summary>
    public static readonly Guid Child = Guid.Parse("33333333-0000-0000-0000-000000000003");

    /// <summary>The id of the pipeline started.</summary>
    public static readonly Guid PipelineIdentity = Guid.Parse("44444444-0000-0000-0000-000000000004");

    /// <summary>The run above the run that starts it, when the chain is longer.</summary>
    public static readonly Guid Grandparent = Guid.Parse("55555555-0000-0000-0000-000000000005");

    /// <summary>An item above the run that starts it that is not a pipeline run.</summary>
    public static readonly Guid Node = Guid.Parse("66666666-0000-0000-0000-000000000006");

    /// <summary>The person a start stated by a variable acts for.</summary>
    public static readonly Guid Person = Guid.Parse("77777777-0000-0000-0000-000000000007");


    /// <summary>Initializes a new instance of the <see cref="RunStarterScenario"/> class: every call the starter makes succeeds, the run that starts it
    /// is a run of "Orders" at the top of its chain, and a chain may hold ten runs.</summary>
    public RunStarterScenario()
    {
        ChainLimit(10);
        var itemType = new Mock<IExecutionItemType>();
        itemType.SetupGet(t => t.Name).Returns("Job");
        var state = new Mock<IExecutionStateType>();
        state.SetupGet(s => s.Name).Returns("Created");
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.Id).Returns(Child);
        item.SetupGet(i => i.State).Returns(state.Object);
        item.SetupGet(i => i.ItemType).Returns(itemType.Object);
        Tracker
            .Setup(t => t.CreateItem(
                It.IsAny<IExecutionItemType>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<DateTimeOffset?>(), It.IsAny<Guid?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IExecutionItem>.Success(item.Object));
        Above(Parent, null, "Orders");
        Tracker
            .Setup(t => t.Complete(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());
        Tracker
            .Setup(t => t.RecordEvent(
                It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Callback<Guid, string, string?, IReadOnlyDictionary<string, object?>?, string?, CancellationToken>((id, type, _, data, _, _) => Events.Add((id, type, data)))
            .ReturnsAsync(GenericResult<IExecutionEvent>.Success(Mock.Of<IExecutionEvent>()));
        Gateways.Setup(g => g.ByName(DataGatewayNames.HostServices)).Returns(Gateway.Object);
        WritesAnswer(GenericResult<int>.Success(1));
        QueueAnswers(PipelineEnqueueResult.Accepted);
        Broadcaster
            .Setup(b => b.BroadcastStatusChange(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
    }

    /// <summary>Gets the execution tracker the starter opens, reads and closes runs through.</summary>
    public Mock<IExecutionTracker> Tracker { get; } = new();

    /// <summary>Gets the pipeline runs the starter's host states, as its PipelineRuns row would.</summary>
    public StatedPipelineRuns PipelineRuns { get; } = new();

    /// <summary>Gets the settings the starter reads the chain limit from.</summary>
    public Mock<IEffectiveSettingsProvider> Settings { get; } = new() { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };

    /// <summary>Gets the gateway the starter writes the run row through.</summary>
    public Mock<IDataGateway> Gateway { get; } = new();

    /// <summary>Gets the gateway provider that hands out <see cref="Gateway"/>, by the name of the host's own services only (FDW-10431).</summary>
    public Mock<IDataGatewayProvider> Gateways { get; } = new(MockBehavior.Strict);

    /// <summary>Gets the pipelines provider the starter reads the pipeline from.</summary>
    public Mock<IPipelineConfigurationProvider> Pipelines { get; } = new();

    /// <summary>Gets the queue the starter hands the run to.</summary>
    public Mock<IPipelineExecutionQueue> Queue { get; } = new();

    /// <summary>Gets the scheduler that holds the places of running runs.</summary>
    public PipelineRunScheduler Scheduler { get; } = new(TimeProvider.System);

    /// <summary>Gets the broadcaster the starter announces the run through.</summary>
    public Mock<IPipelineStatusBroadcaster> Broadcaster { get; } = new();

    /// <summary>Gets the completion signaler a start to be awaited registers with.</summary>
    public Mock<IExecutionCompletionSignaler> Signaler { get; } = new();

    /// <summary>Gets or sets the offers the starter's host reads, or none when it reads none.</summary>
    public Mock<IPipelineOffers>? Offers { get; set; }

    /// <summary>Gets or sets a value indicating whether the starter's host has a completion signaler.</summary>
    public bool HasSignaler { get; set; } = true;

    /// <summary>Gets every request the starter queued, in order.</summary>
    public List<PipelineExecutionRequest> Enqueued { get; } = [];

    /// <summary>Gets every command the starter wrote, in order.</summary>
    public List<IDataCommand> Written { get; } = [];

    /// <summary>Gets every event the starter recorded, in order.</summary>
    public List<(Guid Id, string Type, IReadOnlyDictionary<string, object?>? Data)> Events { get; } = [];

    /// <summary>Gets what each start answered, in order.</summary>
    public List<IGenericResult<Guid>> Starts { get; } = [];

    /// <summary>Gets what each check answered, by the pipeline it was of.</summary>
    public Dictionary<string, IGenericResult> Checks { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets what each check of a list of names answered, in order.</summary>
    public List<IGenericResult> CheckedLists { get; } = [];

    /// <summary>Gets or sets what the wait for the run started answered.</summary>
    public bool? Waited { get; set; }

    /// <summary>Gets or sets the claim of the run that holds its place, in the hand-back scenario.</summary>
    public PipelineRunClaim? Claim { get; set; }

    /// <summary>Gets or sets the place taken by the run that starts the run started, in the hand-back scenario.</summary>
    public PipelineRunPlace? Place { get; set; }

    /// <summary>Gets or sets a value indicating whether the run started took its place while the run that started it waited.</summary>
    public bool ChildRanWhileWaiting { get; set; }

    /// <summary>Gets the starter, built over the scenario's mocks as they stand.</summary>
    public PipelineRunStarter Starter => new(
        Tracker.Object, Gateways.Object, Pipelines.Object, Queue.Object, Scheduler, Broadcaster.Object, TestRunOrigins.Create(), Settings.Object,
        PipelineRuns, HasSignaler ? Signaler.Object : null, NullLogger<PipelineRunStarter>.Instance, Offers?.Object, judgment: new FakeRunStartJudgment());

    /// <summary>The pipelines provider answers the configuration for the pipeline, read by its name or by its id.</summary>
    public void PipelineIs(GraphPipelineConfiguration configuration)
    {
        Pipelines
            .Setup(p => p.Get(It.IsAny<string>(), ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IPipelineImplementationConfiguration>.Success(configuration));
        Pipelines
            .Setup(p => p.Get(It.IsAny<Guid>(), ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IPipelineImplementationConfiguration>.Success(configuration));
    }

    /// <summary>A read of the pipeline of the given name answers the result.</summary>
    public void ReadOfAnswers(string pipeline, IGenericResult<IPipelineImplementationConfiguration> answer)
        => Pipelines
            .Setup(p => p.Get(pipeline, ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(answer);

    /// <summary>The tracker answers the item of the id as a run of the pipeline, under the parent given.</summary>
    public void Above(Guid id, Guid? parent, string pipeline)
        => ItemIs(id, parent, new Dictionary<string, object?>(StringComparer.Ordinal) { ["PipelineName"] = pipeline });

    /// <summary>The tracker answers the item of the id, under the parent given, holding the parameters.</summary>
    public void ItemIs(Guid id, Guid? parent, IReadOnlyDictionary<string, object?> parameters)
    {
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.Id).Returns(id);
        item.SetupGet(i => i.ParentId).Returns(parent);
        item.SetupGet(i => i.Parameters).Returns(parameters);
        Tracker.Setup(t => t.GetItem(id, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IExecutionItem>.Success(item.Object));
    }

    /// <summary>The chain setting states the most runs a chain may hold.</summary>
    public void ChainLimit(int maximum)
        => Settings
            .Setup(s => s.Read<int>(SettingDefinitions.MaxPipelineChainDepth, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<StatedSetting<int>>.Success(StatedSetting<int>.Of(maximum)));

    /// <summary>Every write of the starter answers the result; a write that succeeds is kept.</summary>
    public void WritesAnswer(IGenericResult<int> answer)
        => Gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, _, _) => Written.Add(command))
            .ReturnsAsync(answer);

    /// <summary>Every hand-off to the queue answers the result; a request handed off is kept.</summary>
    public void QueueAnswers(PipelineEnqueueResult answer)
        => Queue
            .Setup(q => q.Enqueue(It.IsAny<PipelineExecutionRequest>(), It.IsAny<CancellationToken>()))
            .Callback<PipelineExecutionRequest, CancellationToken>((request, _) => Enqueued.Add(request))
            .Returns(new ValueTask<PipelineEnqueueResult>(answer));

    /// <summary>A start from the run that starts it, of the pipeline by its id or by its name, with the parameters given.</summary>
    public static PipelineRunStart Start(Guid? id, string? name, bool awaitCompletion, params KeyValuePair<string, string>[] parameters) => new()
    {
        ParentExecutionId = Parent,
        PipelineId = id,
        PipelineName = name,
        TenantId = Tenant,
        RunRoles = ["etl-runner"],
        TriggerSource = "Pipeline:Orders",
        Parameters = parameters,
        AwaitCompletion = awaitCompletion,
    };

    /// <summary>A start of the pipeline whose name a variable held, for a person, which must be offered.</summary>
    public static PipelineRunStart StatedByAVariable(string name) => new()
    {
        ParentExecutionId = Parent,
        PipelineName = name,
        TenantId = Tenant,
        RunRoles = ["etl-runner"],
        TriggerSource = "Pipeline:Orders",
        Parameters = [],
        AwaitCompletion = false,
        PersonId = Person,
        RequiresOffer = true,
    };
}

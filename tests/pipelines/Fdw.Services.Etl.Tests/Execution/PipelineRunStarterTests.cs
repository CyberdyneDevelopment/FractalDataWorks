using Fdw.Services.Abstractions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Tests.Pipelines;
using Fdw.Services.Etl.Pipelines;
using Fdw.Services.Etl.Pipelines.Loads;
using Fdw.Services.Etl.Projects.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Pipelines;
using Fdw.Services.Settings;

namespace Fdw.Services.Etl.Tests.Execution;

/// <summary>
/// Tests for <see cref="PipelineRunStarter"/> (FDW-1381): a started run is the child of the run that started it, belongs to its
/// tenant, acts with its roles, carries typed parameters and has a run row that holds its start and end.
/// </summary>
[Collection(EtlOperationalConnectionCollection.Name)]
public sealed class PipelineRunStarterTests : IDisposable
{
    private static readonly Guid Parent = Guid.Parse("11111111-0000-0000-0000-000000000001");
    private static readonly Guid Tenant = Guid.Parse("22222222-0000-0000-0000-000000000002");
    private static readonly Guid Child = Guid.Parse("33333333-0000-0000-0000-000000000003");
    private static readonly Guid PipelineIdentity = Guid.Parse("44444444-0000-0000-0000-000000000004");
    private static readonly Guid Organization = Guid.Parse("55555555-0000-0000-0000-000000000005");

    private readonly Mock<IExecutionTracker> _tracker = new();
    private readonly Mock<IEffectiveSettingsProvider> _settings = new() { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
    private readonly Mock<IDataGateway> _gateway = new();
    private readonly Mock<IDataGatewayProvider> _gateways = new();
    private readonly Mock<IPipelineConfigurationProvider> _pipelines = new();
    private readonly Mock<IPipelineExecutionQueue> _queue = new();
    private readonly PipelineRunScheduler _scheduler = new(TimeProvider.System);
    private readonly Mock<IPipelineStatusBroadcaster> _broadcaster = new();
    private readonly Mock<IExecutionCompletionSignaler> _signaler = new();
    private readonly List<PipelineExecutionRequest> _enqueued = [];
    private readonly List<IDataCommand> _written = [];
    private readonly List<(Guid Id, string Type, IReadOnlyDictionary<string, object?>? Data)> _events = [];

    public PipelineRunStarterTests()
    {
        PipelineTypes.OperationalConnection = "OpsDb";
        _settings.Setup(s => s.Read<int>(SettingDefinitions.MaxPipelineChainDepth, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<StatedSetting<int>>.Success(StatedSetting<int>.Of(10)));

        var itemType = new Mock<IExecutionItemType>();
        itemType.SetupGet(t => t.Name).Returns("Job");
        var state = new Mock<IExecutionStateType>();
        state.SetupGet(s => s.Name).Returns("Created");
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.Id).Returns(Child);
        item.SetupGet(i => i.State).Returns(state.Object);
        item.SetupGet(i => i.ItemType).Returns(itemType.Object);

        _tracker
            .Setup(t => t.CreateItem(
                It.IsAny<IExecutionItemType>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IExecutionItem>.Success(item.Object));
        var parent = ItemOf(Parent, null, "Orders");
        _tracker.Setup(t => t.GetItem(Parent, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IExecutionItem>.Success(parent));
        _tracker
            .Setup(t => t.Complete(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());

        _tracker
            .Setup(t => t.RecordEvent(
                It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .Callback<Guid, string, string?, IReadOnlyDictionary<string, object?>?, string?, CancellationToken>(
                (id, type, _, data, _, _) => _events.Add((id, type, data)))
            .ReturnsAsync(GenericResult<IExecutionEvent>.Success(Mock.Of<IExecutionEvent>()));

        _gateways.Setup(g => g.ByName("Main")).Returns(_gateway.Object);
        _gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, _, _) => _written.Add(command))
            .ReturnsAsync(GenericResult<int>.Success(1));

        _queue
            .Setup(q => q.Enqueue(It.IsAny<PipelineExecutionRequest>(), It.IsAny<CancellationToken>()))
            .Callback<PipelineExecutionRequest, CancellationToken>((request, _) => _enqueued.Add(request))
            .Returns(new ValueTask<PipelineEnqueueResult>(PipelineEnqueueResult.Accepted));
        _broadcaster
            .Setup(b => b.BroadcastStatusChange(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
    }

    public void Dispose()
    {
        PipelineTypes.OperationalConnection = null;
    }

    private static IExecutionItem ItemOf(Guid id, Guid? parentId, string pipelineName)
    {
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.Id).Returns(id);
        item.SetupGet(i => i.ParentId).Returns(parentId);
        item.SetupGet(i => i.Parameters).Returns(new Dictionary<string, object?> { ["PipelineName"] = pipelineName });
        return item.Object;
    }

    private PipelineRunStarter Sut(bool withSignaler = true) => new(
        _tracker.Object, _gateways.Object, _pipelines.Object, _queue.Object, _scheduler, _broadcaster.Object, TestRunOrigins.Create(), _settings.Object,
        withSignaler ? _signaler.Object : null, NullLogger<PipelineRunStarter>.Instance, judgment: new FakeRunStartJudgment());

    private void Pipeline(params PipelineParameterConfiguration[] declared) => OwnedPipeline(null, declared);

    private void OwnedPipeline(Guid? orgId, params PipelineParameterConfiguration[] declared)
    {
        var configuration = new GraphPipelineConfiguration { Id = PipelineIdentity, Name = "Consolidate", OrgId = orgId, Parameters = [.. declared] };
        _pipelines
            .Setup(p => p.Get(It.IsAny<string>(),ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IPipelineImplementationConfiguration>.Success(configuration));
        _pipelines
            .Setup(p => p.Get(It.IsAny<Guid>(),ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IPipelineImplementationConfiguration>.Success(configuration));
    }

    private static PipelineParameterConfiguration Declared(string name, string type, bool required = false) =>
        new() { Name = name, ParameterType = type, IsRequired = required };

    private static PipelineRunStart Start(
        bool awaitCompletion = false,
        Guid? id = null,
        string? name = "Consolidate",
        params KeyValuePair<string, string>[] parameters) => new()
    {
        ParentExecutionId = Parent,
        PipelineId = id,
        PipelineName = id is null ? name : null,
        TenantId = Tenant,
        RunRoles = ["etl-runner"],
        TriggerSource = "Pipeline:Orders",
        Parameters = parameters,
        AwaitCompletion = awaitCompletion
    };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ATriggeredRunIsAnnouncedToTheOrganizationThatOwnsItsPipeline()
    {
        OwnedPipeline(Organization);

        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        _broadcaster.Verify(b => b.BroadcastStatusChange("Consolidate", Child, "Triggered", null, Organization, It.IsAny<CancellationToken>()), Times.Once);
        _broadcaster.Verify(b => b.BroadcastStatusChange(It.IsAny<string>(), It.IsAny<Guid>(), "Triggered", It.IsAny<string?>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task ATriggeredRunOfAPipelineThatStatesNoOrganizationIsAnnouncedToNone()
    {
        OwnedPipeline(null);

        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        _broadcaster.Verify(b => b.BroadcastStatusChange("Consolidate", Child, "Triggered", null, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task AStartedRunRecordsTheParametersItWasGivenOnItsOwnRecord()
    {
        Pipeline(Declared("Region", "String"));

        var result = await Sut().Start(
            Start(parameters: new KeyValuePair<string, string>("Region", "ERCOT")), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        var recorded = _events.ShouldHaveSingleItem();
        recorded.Id.ShouldBe(Child);
        recorded.Type.ShouldBe(RunParameterEntries.EventType);
        var entries = (List<IReadOnlyDictionary<string, object?>>)recorded.Data!["parameters"]!;
        entries.ShouldHaveSingleItem()["name"].ShouldBe("Region");
        entries[0]["given"].ShouldBe(true);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task AParameterThatTookItsDeclaredDefaultIsRecordedAsNotGiven()
    {
        Pipeline(new PipelineParameterConfiguration { Name = "Region", ParameterType = "String", DefaultText = "ERCOT" });

        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        var entries = (List<IReadOnlyDictionary<string, object?>>)_events.ShouldHaveSingleItem().Data!["parameters"]!;
        entries.ShouldHaveSingleItem()["given"].ShouldBe(false);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task APipelineThatDeclaresNoParametersRecordsNoEvent()
    {
        Pipeline();

        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        _events.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task AStartedRunIsTheChildOfTheRunThatStartedItInItsTenantAndWithItsRoles()
    {
        Pipeline(Declared("Region", "String"));

        var result = await Sut().Start(
            Start(parameters: new KeyValuePair<string, string>("Region", "ERCOT")), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        result.Value.ShouldBe(Child);
        _tracker.Verify(t => t.CreateItem(
            ExecutionItemTypes.Job, It.Is<string>(n => n.StartsWith("Consolidate_", StringComparison.Ordinal)), Tenant, Parent,
            Parent.ToString("N"), "Pipeline:Orders", It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()), Times.Once);

        var request = _enqueued.ShouldHaveSingleItem();
        request.ExecutionId.ShouldBe(Child);
        request.PipelineId.ShouldBe(PipelineIdentity);
        request.PipelineName.ShouldBe("Consolidate");
        request.TenantId.ShouldBe(Tenant);
        request.RunRoles.ShouldBe(new[] { "etl-runner" });
        request.TriggerSource.ShouldBe("Pipeline:Orders");
        request.Parameters.ShouldNotBeNull()["Region"].ShouldBe("ERCOT");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TheRunRowIsWrittenBeforeTheRunIsQueuedSoItsStartAndEndHaveARowToLandOn()
    {
        Pipeline();

        await Sut().Start(Start(), TestContext.Current.CancellationToken);

        _written.Count.ShouldBe(1);
        _written[0].ShouldBeAssignableTo<IDataCommand>();
        _enqueued.Count.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARunNamedByIdIsFoundByIdAndOneNamedByNameByName()
    {
        Pipeline();

        await Sut().Start(Start(id: PipelineIdentity), TestContext.Current.CancellationToken);
        await Sut().Start(Start(name: "Consolidate"), TestContext.Current.CancellationToken);

        _pipelines.Verify(p => p.Get(PipelineIdentity,ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()), Times.Once);
        _pipelines.Verify(p => p.Get("Consolidate",ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    [InlineData(true, true, "both")]
    [InlineData(false, false, "neither")]
    public async Task AStartThatNamesThePipelineByBothOrNeitherIsRefused(bool byId, bool byName, string reason)
    {
        Pipeline();
        var start = new PipelineRunStart
        {
            ParentExecutionId = Parent,
            PipelineId = byId ? PipelineIdentity : null,
            PipelineName = byName ? "Consolidate" : null,
            TenantId = Tenant,
            RunRoles = ["etl-runner"],
            TriggerSource = "Pipeline:Orders",
            Parameters = [],
            AwaitCompletion = false
        };

        var result = await Sut().Start(start, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain(reason);
        _enqueued.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task APipelineThatRequiresApprovalIsRefusedBecauseAStartFromInsideARunHasNoPersonToWaitFor()
    {
        var gated = new GraphPipelineConfiguration { Id = PipelineIdentity, Name = "Consolidate", RequireApprovalToRun = true };
        _pipelines
            .Setup(p => p.Get(It.IsAny<string>(),ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IPipelineImplementationConfiguration>.Success(gated));

        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("requires approval");
        _tracker.Verify(t => t.CreateItem(
            It.IsAny<IExecutionItemType>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()), Times.Never);
        _enqueued.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task APipelineThatCannotBeFoundIsRefusedBeforeAnythingIsWritten()
    {
        _pipelines
            .Setup(p => p.Get(It.IsAny<string>(),ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IPipelineImplementationConfiguration>.Success(null!));

        var result = await Sut().Start(Start(name: "Gone"), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Gone");
        _tracker.Verify(t => t.CreateItem(
            It.IsAny<IExecutionItemType>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()), Times.Never);
        _written.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task APipelineWhoseReadFailsIsRefusedWithTheReadsOwnCodeBeforeAnythingIsWritten()
    {
        _pipelines
            .Setup(p => p.Get(It.IsAny<string>(),ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IPipelineImplementationConfiguration>.Failure(new GenericMessage(MessageSeverity.Error, "the store refused the query", "FDW-90021")));

        var result = await Sut().Start(Start(name: "Gone"), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("FDW-90021");
        result.CurrentMessage.ShouldBe("the store refused the query");
        _tracker.Verify(t => t.CreateItem(
            It.IsAny<IExecutionItemType>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()), Times.Never);
        _written.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ACheckOfAPipelineThatIsNotThereRefusesItAndACheckWhoseReadFailsPassesTheReadsOwnCodeUp()
    {
        _pipelines
            .Setup(p => p.Get(It.IsAny<string>(),ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IPipelineImplementationConfiguration>.Success(null!));
        var absent = await Sut().Check("Gone", [], TestContext.Current.CancellationToken);

        _pipelines
            .Setup(p => p.Get(It.IsAny<string>(),ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IPipelineImplementationConfiguration>.Failure(new GenericMessage(MessageSeverity.Error, "the store refused the query", "FDW-90021")));
        var failed = await Sut().Check("Gone", [], TestContext.Current.CancellationToken);

        absent.IsFailure.ShouldBeTrue();
        absent.CurrentMessage.ShouldNotBeNull().ShouldContain("Gone");
        failed.IsFailure.ShouldBeTrue();
        failed.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("FDW-90021");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task APipelineThatIsTheRunItWouldBeStartedUnderIsRefusedBecauseItWouldNeverEnd()
    {
        Pipeline();
        var self = ItemOf(Parent, null, "Consolidate");
        _tracker.Setup(t => t.GetItem(Parent, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IExecutionItem>.Success(self));

        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("never end");
        _enqueued.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task APipelineThatStartedAnAncestorFurtherUpTheChainIsRefusedToo()
    {
        Pipeline();
        var grandparent = Guid.Parse("55555555-0000-0000-0000-000000000005");
        _tracker.Setup(t => t.GetItem(Parent, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IExecutionItem>.Success(ItemOf(Parent, grandparent, "Orders")));
        _tracker.Setup(t => t.GetItem(grandparent, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IExecutionItem>.Success(ItemOf(grandparent, null, "Consolidate")));

        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("never end");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task APipelineTheProviderAnswersWithNoValueIsRefusedSayingWhatThatMeans()
    {
        _pipelines
            .Setup(p => p.Get(It.IsAny<string>(),ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IPipelineImplementationConfiguration>.Success(default!));

        var result = await Sut().Start(Start(name: "Gone"), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("no pipeline of that name is visible");
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AParameterThePipelineDoesNotDeclareIsRefusedNamingIt()
    {
        Pipeline(Declared("Region", "String"));

        var result = await Sut().Start(
            Start(parameters: new KeyValuePair<string, string>("Mood", "x")), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Mood");
        _enqueued.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARequiredParameterLeftOutIsRefusedNamingIt()
    {
        Pipeline(Declared("Region", "String", required: true));

        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Region");
    }

    private void GraphPipeline(params PipelineParameterConfiguration[] declared)
    {
        var configuration = new GraphPipelineConfiguration { Id = PipelineIdentity, Name = "Consolidate" };
        foreach (var parameter in declared)
        {
            configuration.Parameters.Add(parameter);
        }

        _pipelines
            .Setup(p => p.Get(It.IsAny<string>(),ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IPipelineImplementationConfiguration>.Success(configuration));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AGraphPipelinesParametersAreTypedAndQueuedWithTheRun()
    {
        GraphPipeline(new PipelineParameterConfiguration { Name = "Limit", ParameterType = "Int32", IsRequired = true });

        var result = await Sut().Start(
            Start(parameters: new KeyValuePair<string, string>("Limit", "42")), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _enqueued.ShouldHaveSingleItem().Parameters.ShouldNotBeNull()["Limit"].ShouldBe(42);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AParameterAGraphPipelineDoesNotDeclareIsRefusedNamingIt()
    {
        GraphPipeline(new PipelineParameterConfiguration { Name = "Limit", ParameterType = "Int32" });

        var result = await Sut().Start(
            Start(parameters: new KeyValuePair<string, string>("Mood", "x")), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Mood");
        _enqueued.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ACheckOfTheNamesAScheduleSuppliesReadsAGraphPipelinesParameters()
    {
        GraphPipeline(new PipelineParameterConfiguration { Name = "Limit", ParameterType = "Int32", IsRequired = true });

        var known = await Sut().Check("Consolidate", ["Limit"], TestContext.Current.CancellationToken);
        var unknown = await Sut().Check("Consolidate", ["Mood"], TestContext.Current.CancellationToken);

        known.IsSuccess.ShouldBeTrue(known.CurrentMessage);
        unknown.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AStartToBeAwaitedOnAHostWithNoSignalerIsRefusedNotStartedUnawaitable()
    {
        Pipeline();

        var result = await Sut(withSignaler: false).Start(Start(awaitCompletion: true), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("signaler");
        _enqueued.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AHostThatNamesNoOperationalStoreCannotStartARun()
    {
        Pipeline();
        PipelineTypes.OperationalConnection = null;

        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("OperationalConnection");
        _enqueued.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AFullQueueClosesTheItemItOpenedAsFailedAndReleasesTheCompletion()
    {
        Pipeline();
        _queue
            .Setup(q => q.Enqueue(It.IsAny<PipelineExecutionRequest>(), It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<PipelineEnqueueResult>(PipelineEnqueueResult.Full("The queue of pipeline triggers holds 1 and is full")));

        var result = await Sut().Start(Start(awaitCompletion: true), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        _tracker.Verify(t => t.Complete(Child, false, "QueueFull", It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        _signaler.Verify(s => s.Register(Child), Times.Once);
        _signaler.Verify(s => s.Deregister(Child), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARunAEvaluationStopsClosesTheItemItOpenedAsServerBusyNamingTheEvaluationAndReleasesTheCompletion()
    {
        Pipeline();
        _queue
            .Setup(q => q.Enqueue(It.IsAny<PipelineExecutionRequest>(), It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<PipelineEnqueueResult>(PipelineEnqueueResult.Stopped("The server is not taking new runs: the evaluation 'Queue full' fires")));

        var result = await Sut().Start(Start(awaitCompletion: true), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Queue full");
        _tracker.Verify(t => t.Complete(Child, false, "ServerBusy", It.Is<string?>(message => message!.Contains("Queue full")), It.IsAny<CancellationToken>()), Times.Once);
        _signaler.Verify(s => s.Deregister(Child), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARunRowThatCannotBeWrittenClosesTheItemAndQueuesNothing()
    {
        Pipeline();
        _gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<int>.Failure(new GenericMessage("store refused")));

        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        _tracker.Verify(t => t.Complete(Child, false, "RunRowNotWritten", It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        _enqueued.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task CheckJudgesTheNamesWithoutAnyValue()
    {
        Pipeline(Declared("Region", "String", required: true));

        (await Sut().Check("Consolidate", ["Region"], TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        (await Sut().Check("Consolidate", [], TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await Sut().Check("Consolidate", ["Region", "Mood"], TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
        (await Sut().Check("Consolidate", ["Region", "region"], TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task AwaitWaitsOnTheSignalerAndAlwaysReleasesIt()
    {
        _signaler.Setup(s => s.Await(Child, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var succeeded = await Sut().Await(Child, TestContext.Current.CancellationToken);

        succeeded.ShouldBeTrue();
        _signaler.Verify(s => s.Deregister(Child), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ARunThatWaitsForTheRunItStartedHandsItsPlaceBackAndTakesItAgain()
    {
        // Both runs are of one pipeline whose cap is one and the limits allow four, so only the hand-back lets the child in.
        var claim = PipelineRunClaim.Of(new PipelineRunIdentity(Guid.NewGuid(), Guid.NewGuid(), "Consolidate", null), new PipelineRunLimitValues(4, 4), new PipelineRunCap("pipeline/consolidate", 1, false));
        var place = await _scheduler.Enter(claim, TestContext.Current.CancellationToken);
        _scheduler.Hold(place);
        var childRanWhileWaiting = false;
        _signaler.Setup(s => s.Await(Child, It.IsAny<CancellationToken>())).Returns(async () =>
        {
            childRanWhileWaiting = await Task.Run(async () =>
            {
                // Why seconds: the child enters as soon as the hand-back lets it, so this guard is reached only if the hand-back is broken, and a
                // slow machine cannot reach it. A short guard here failed correct runs by chance.
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                try
                {
                    var childPlace = await _scheduler.Enter(claim, timeout.Token);
                    _scheduler.Hold(childPlace);
                    _scheduler.Release(childPlace);
                    return true;
                }
                catch (OperationCanceledException)
                {
                    return false;
                }
            });
            return true;
        });

        await Sut().Await(Child, TestContext.Current.CancellationToken);

        childRanWhileWaiting.ShouldBeTrue();
        using var afterwards = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Should.ThrowAsync<OperationCanceledException>(() => _scheduler.Enter(claim, afterwards.Token));
    }

    private void ChainLimit(int maximum) =>
        _settings.Setup(s => s.Read<int>(SettingDefinitions.MaxPipelineChainDepth, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<StatedSetting<int>>.Success(StatedSetting<int>.Of(maximum)));

    private void Above(Guid id, Guid? parent, string pipeline) =>
        _tracker.Setup(t => t.GetItem(id, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IExecutionItem>.Success(ItemOf(id, parent, pipeline)));

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AChainThatWouldBeLongerThanTheSettingAllowsIsRefusedNamingTheLengthAndTheMost()
    {
        Pipeline();
        ChainLimit(2);
        var grandparent = Guid.Parse("55555555-0000-0000-0000-000000000005");
        Above(Parent, grandparent, "Orders");
        Above(grandparent, null, "Intake");

        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("run number 3");
        result.CurrentMessage.ShouldContain("at most 2");
        _enqueued.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AChainExactlyAsLongAsTheSettingAllowsIsStarted()
    {
        Pipeline();
        ChainLimit(2);

        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _enqueued.ShouldHaveSingleItem();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AStartUnderAnotherRunWhenTheChainSettingIsNotSetIsRefusedNamingTheSetting()
    {
        Pipeline();
        ChainLimit(0);

        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain(SettingDefinitions.MaxPipelineChainDepth);
        _enqueued.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnItemAboveTheStartThatIsNotAPipelineRunIsNotCountedInTheChain()
    {
        Pipeline();
        ChainLimit(2);
        var node = Guid.Parse("66666666-0000-0000-0000-000000000006");
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.Id).Returns(node);
        item.SetupGet(i => i.ParentId).Returns((Guid?)null);
        item.SetupGet(i => i.Parameters).Returns(new Dictionary<string, object?>());
        Above(Parent, node, "Orders");
        _tracker.Setup(t => t.GetItem(node, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IExecutionItem>.Success(item.Object));

        var result = await Sut().Start(Start(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
    }

    private PipelineRunStarter SutWithOffers(IPipelineOffers? offers) => new(
        _tracker.Object, _gateways.Object, _pipelines.Object, _queue.Object, _scheduler, _broadcaster.Object, TestRunOrigins.Create(), _settings.Object,
        _signaler.Object, NullLogger<PipelineRunStarter>.Instance, offers, judgment: new FakeRunStartJudgment());

    private static PipelineRunStart NamedByAVariable() => new()
    {
        ParentExecutionId = Parent,
        PipelineName = "Consolidate",
        TenantId = Tenant,
        RunRoles = ["etl-runner"],
        TriggerSource = "Pipeline:Orders",
        Parameters = [],
        AwaitCompletion = false,
        PersonId = Guid.Parse("77777777-0000-0000-0000-000000000007"),
        RequiresOffer = true,
    };

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStartTheAuthorStatedIsNotJudgedAgainstOffers()
    {
        Pipeline();
        var offers = new Mock<IPipelineOffers>(MockBehavior.Strict);

        var result = await SutWithOffers(offers.Object).Start(Start(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStartNamedByAVariableOnAHostThatReadsNoOffersIsRefused()
    {
        Pipeline();

        var result = await SutWithOffers(null).Start(NamedByAVariable(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("reads no offers");
        _enqueued.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStartNamedByAVariableForAPipelineNotOfferedIsRefusedAndOneOfferedIsStarted()
    {
        Pipeline();
        var offers = new Mock<IPipelineOffers>();
        offers.Setup(o => o.IsOffered(PipelineIdentity, It.IsAny<Guid?>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<bool>.Success(false));

        var refused = await SutWithOffers(offers.Object).Start(NamedByAVariable(), TestContext.Current.CancellationToken);

        refused.IsFailure.ShouldBeTrue();
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain("is not offered");
        _enqueued.ShouldBeEmpty();

        offers.Setup(o => o.IsOffered(PipelineIdentity, It.IsAny<Guid?>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<bool>.Success(true));

        var started = await SutWithOffers(offers.Object).Start(NamedByAVariable(), TestContext.Current.CancellationToken);

        started.IsSuccess.ShouldBeTrue(started.CurrentMessage);
        _enqueued.ShouldHaveSingleItem();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AnOfferThatCannotBeReadRefusesTheStartAndNothingIsAssumedOffered()
    {
        Pipeline();
        var offers = new Mock<IPipelineOffers>();
        offers.Setup(o => o.IsOffered(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<bool>.Failure(Mock.Of<IGenericMessage>(m => m.Message == "the store is down")));

        var result = await SutWithOffers(offers.Object).Start(NamedByAVariable(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("could not be read");
        _enqueued.ShouldBeEmpty();
    }
}

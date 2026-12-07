using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Tests.Execution;
using Fdw.Services.Etl.Tests.Pipelines;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Notifications;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Fdw.Tests.Shared;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of StartUnderAGlobalRun.feature: the run starter over the real execution tracker and a store held in memory, acting as a run of the global
/// tenant, the context the runner gives a run that no person started (FDW-7989).
/// </summary>
[Binding]
internal sealed class StartUnderAGlobalRunSteps(StartUnderAGlobalRunScenario scenario)
{
    private static readonly Guid Global = Guid.Parse("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF");
    private static readonly Guid EventPipeline = Guid.Parse("0e000000-0000-0000-0000-00000000000e");
    private static readonly Guid Consolidate = Guid.Parse("0f000000-0000-0000-0000-00000000000f");

    // The operational connection is one static that many test classes set (FDW-7989, r463). The feature is tagged nonparallelizable, so the xUnit v3
    // generator puts it in Reqnroll's collection that runs alone (DisableParallelization); xUnit v3 does not read an xunit:collection tag. The value
    // the scenario found is given back, as the classes of EtlOperationalConnectionCollection do.
    private string? _connectionBefore;
    private bool _connectionSet;

    [AfterScenario]
    public void GiveBackTheOperationalConnection()
    {
        if (_connectionSet)
            PipelineTypes.OperationalConnection = _connectionBefore;
    }

    [Given("a run started by an event in the global tenant, its job item recorded in the global tenant")]
    public void GivenARunRecordedInTheGlobalTenant() => scenario.Run = scenario.Store.Add("OnArrival_20261129", Global, pipelineName: "OnArrival");

    [Given("a run started by an event in the global tenant, its job item recorded with the empty tenant")]
    public void GivenARunRecordedWithTheEmptyTenant() => scenario.Run = scenario.Store.Add("OnArrival_20261129", Guid.Empty, pipelineName: "OnArrival");

    [Given("a run request of the pipeline {string} whose tenant is empty and which states no person")]
    public void GivenARunRequestWithTheEmptyTenant(string pipeline) => scenario.Request = new PipelineExecutionRequest
    {
        ExecutionId = Guid.NewGuid(),
        PipelineId = Consolidate,
        PipelineName = pipeline,
        TriggerSource = "Event",
        TenantId = Guid.Empty,
        RunRoles = ["etl-runner"],
    };

    [When("its Execute pipeline step starts the pipeline {string}")]
    public async Task WhenItsStepStartsThePipeline(string pipeline)
    {
        _connectionBefore = PipelineTypes.OperationalConnection;
        _connectionSet = true;
        PipelineTypes.OperationalConnection = "OpsDb";
        var run = scenario.Run.ShouldNotBeNull();
        scenario.Last = await Starter(pipeline).Start(
            new PipelineRunStart
            {
                ParentExecutionId = run.Id,
                PipelineName = pipeline,
                TenantId = Global,
                RunRoles = ["etl-runner"],
                TriggerSource = "Step:start",
                Parameters = [],
                AwaitCompletion = false,
            },
            TestContext.Current.CancellationToken);
    }

    [When("the run's identity is resolved")]
    public async Task WhenTheRunsIdentityIsResolved()
    {
        var grants = new Mock<IRoleGrants>();
        grants
            .Setup(g => g.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyCollection<string>>.Success(["pipelines:read"]));
        var services = new ServiceCollection().AddSingleton(grants.Object).BuildServiceProvider();
        scenario.Last = await PipelineRequestProcessor.ResolveRunIdentity(
            services, scenario.Request.ShouldNotBeNull(), NullLogger.Instance, TestContext.Current.CancellationToken);
    }

    [Then("the start succeeds")]
    public void ThenTheStartSucceeds() => Last().IsSuccess.ShouldBeTrue(Last().CurrentMessage);

    [Then("the child run is recorded in the global tenant under the run's job item")]
    public void ThenTheChildIsRecordedUnderTheRun()
    {
        var child = scenario.Store.Items.Where(item => item.ParentExecutionItemId == scenario.Run!.Id).ShouldHaveSingleItem();
        child.TenantId.ShouldBe(Global);
        child.RootExecutionItemId.ShouldBe(scenario.Run!.RootExecutionItemId);
    }

    [Then("the start is refused, saying the run's job item was recorded without a tenant")]
    public void ThenTheStartIsRefused()
    {
        Last().IsSuccess.ShouldBeFalse();
        Last().CurrentMessage.ShouldNotBeNull().ShouldContain("was recorded without a tenant");
    }

    [Then("no child run is recorded")]
    public void ThenNoChildRunIsRecorded() => scenario.Store.Items.ShouldNotContain(item => item.ParentExecutionItemId == scenario.Run!.Id);

    [Then("the run is refused with the code {string}")]
    public void ThenTheRunIsRefusedWithTheCode(string code)
    {
        Last().IsSuccess.ShouldBeFalse();
        Last().Messages.Select(m => m.Code).ShouldContain(code);
    }

    private IGenericResult Last() => scenario.Last.ShouldNotBeNull();

    // The starter of a host that queues its runs, over the real tracker, called as the run of the global tenant that the event started.
    private PipelineRunStarter Starter(string pipeline)
    {
        var configuration = new GraphPipelineConfiguration { Id = Consolidate, Name = pipeline };
        var pipelines = new Mock<IPipelineConfigurationProvider>();
        pipelines
            .Setup(p => p.Get(It.IsAny<string>(), ConfigurationLevels.WholeAggregate, It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IPipelineImplementationConfiguration>.Success(configuration));
        var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxPipelineChainDepth, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<StatedSetting<int>>.Success(StatedSetting<int>.Of(10)));
        var queue = new Mock<IPipelineExecutionQueue>();
        queue
            .Setup(q => q.Enqueue(It.IsAny<PipelineExecutionRequest>(), It.IsAny<CancellationToken>()))
            .Returns(new ValueTask<PipelineEnqueueResult>(PipelineEnqueueResult.Accepted));
        var broadcaster = new Mock<IPipelineStatusBroadcaster>();
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(new TenantRunAuthenticationContext(EventPipeline, "OnArrival", Global, ["etl-runner"], []));
        var tracker = new ExecutionTrackingService(scenario.Store.Gateways, NullLoggerFactory.Instance, accessor.Object, new ExecutionReachStore().Scopes(accessor.Object), "OpsDb");

        return new PipelineRunStarter(
            tracker, scenario.Store.Gateways, pipelines.Object, queue.Object, new PipelineRunScheduler(TimeProvider.System), broadcaster.Object,
            TestRunOrigins.Create(), settings.Object, null, NullLogger<PipelineRunStarter>.Instance, judgment: new FakeRunStartJudgment());
    }
}

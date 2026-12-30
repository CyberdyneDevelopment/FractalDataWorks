using System.Threading;
using Fdw.Services.Buffering;
using Fdw.Services.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Projects.Abstractions;
using Fdw.Services.Etl.Projects.Abstractions.Configuration;
using Fdw.Services.Etl.Projects.Abstractions.TypeCollections;
using Fdw.Services.Etl.Projects.Execution;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Notifications;
using Fdw.Services.Resiliency.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Projects.Tests.Execution;

/// <summary>
/// The statuses an orchestration run broadcasts about itself reach the organization that owns the pipelines it runs (FDW-5986).
/// </summary>
public sealed class OrchestrationNodeOrchestratorBroadcastTests
{
    private static readonly Guid Org = Guid.Parse("aaaaaaaa-0000-0000-0000-00000000000a");
    private static readonly Guid Pipeline = Guid.Parse("11111111-0000-0000-0000-000000000001");
    private static readonly Guid Node = Guid.Parse("22222222-0000-0000-0000-000000000002");
    private static readonly Guid Run = Guid.Parse("99999999-0000-0000-0000-000000000009");
    private static readonly Guid Tenant = Guid.Parse("44444444-0000-0000-0000-000000000004");
    private static readonly Guid Started = Guid.Parse("55555555-0000-0000-0000-000000000005");

    private static async Task<Mock<IPipelineStatusBroadcaster>> Execute(bool pipelineSucceeds, Guid? pipelineOrg) =>
        (await Execute(
            pipelineSucceeds ? Result.Succeeded() : Failure.From(new GenericMessage("the pipeline failed")), pipelineOrg)).Broadcaster;

    private static async Task<(Mock<IPipelineStatusBroadcaster> Broadcaster, Mock<IExecutionTracker> Tracker)> Execute(
        Result pipelineEnded, Guid? pipelineOrg, Result<IOrchestrationNodeImplementationConfiguration>? nodeRead = null)
    {
        var root = new OrchestrationNodeImplementationConfiguration
        {
            Id = Node,
            NodeTypeId = OrchestrationNodeTypes.ByName("Step").Id,
            Name = "Nightly",
            Children = [],
            PipelineMemberships = [new OrchestrationNodePipelineMembershipConfiguration { PipelineId = Pipeline, Ordinal = 0 }]
        };
        var nodes = new Mock<IOrchestrationNodeConfigurationProvider>();
        nodes
            .Setup(n => n.Get(Node,ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(nodeRead ?? Result<IOrchestrationNodeImplementationConfiguration>.Succeeded(root));
        var policy = new ExecutionPolicySnapshot("ContinueStage", "ContinueProject", 1, false, false, false, null);
        var resolver = new Mock<IEffectivePolicyResolver>();
        resolver
            .Setup(r => r.ResolveForRootNode(It.IsAny<IOrchestrationNodeImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ExecutionPolicySnapshot>.Succeeded(policy));
        var tracker = new Mock<IExecutionTracker>();
        tracker
            .Setup(t => t.TransitionState(It.IsAny<Guid>(), It.IsAny<IExecutionStateType>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        tracker
            .Setup(t => t.Close(It.IsAny<Guid>(), It.IsAny<IExecutionStateType>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        var starter = new Mock<IPipelineRunStarter>();
        starter
            .Setup(s => s.Start(It.IsAny<PipelineRunStart>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<Guid>.Succeeded(Started));
        starter.Setup(s => s.Await(Started, It.IsAny<CancellationToken>())).ReturnsAsync(pipelineEnded);
        var configuration = new Mock<IPipelineImplementationConfiguration>();
        configuration.SetupGet(c => c.OrganizationId).Returns(pipelineOrg);
        var pipelines = new Mock<IPipelineConfigurationProvider>();
        pipelines
            .Setup(p => p.Get(Pipeline,ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IPipelineImplementationConfiguration>.Succeeded(configuration.Object));
        var broadcaster = new Mock<IPipelineStatusBroadcaster>();

        var orchestrator = new OrchestrationNodeOrchestrator(
            nodes.Object, resolver.Object, Mock.Of<IResiliencyExecutor>(), tracker.Object, starter.Object, broadcaster.Object, pipelines.Object,
            new OrchestrationNodeRecords(tracker.Object), new BufferedRunWriters(), NullLogger<OrchestrationNodeOrchestrator>.Instance);

        await orchestrator.Execute(
            new OrchestrationNodeExecutionRequest { ExecutionId = Run, RootNodeId = Node, TriggerSource = "Api", TenantId = Tenant, RunRoles = ["etl-runner"] },
            TestContext.Current.CancellationToken);
        return (broadcaster, tracker);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ARunsStartAndSuccessAreBroadcastToTheOrganizationOfItsPipelines()
    {
        var broadcaster = await Execute(pipelineSucceeds: true, pipelineOrg: Org);

        broadcaster.Verify(b => b.BroadcastStatusChange("Nightly", Run, "Running", null, Org, It.IsAny<CancellationToken>()), Times.Once);
        broadcaster.Verify(b => b.BroadcastStatusChange("Nightly", Run, "Succeeded", null, Org, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ARunsFailureIsBroadcastToTheOrganizationOfItsPipelines()
    {
        var broadcaster = await Execute(pipelineSucceeds: false, pipelineOrg: Org);

        broadcaster.Verify(b => b.BroadcastStatusChange("Nightly", Run, "Failed", null, Org, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task ARunWhosePipelineWasCancelledEndsCancelledNotFailed()
    {
        // FDW-6065: the starter's Await answered a bool, so a cancelled pipeline ended its orchestration run Failed.
        var (broadcaster, tracker) = await Execute(Cancelled.From(new GenericMessage("the pipeline was cancelled")), Org);

        tracker.Verify(
            t => t.Close(Run, It.Is<IExecutionStateType>(s => string.Equals(s.Name, "Cancelled", StringComparison.Ordinal)), "Cancelled", It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Once);
        broadcaster.Verify(b => b.BroadcastStatusChange("Nightly", Run, "Cancelled", null, Org, It.IsAny<CancellationToken>()), Times.Once);
        broadcaster.Verify(b => b.BroadcastStatusChange("Nightly", Run, "Failed", null, Org, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task ARunWhoseNodeCannotBeReadKeepsWhatFailedInItsRecordWithoutTheTextOfTheStore()
    {
        // FDW-10711: the record of the run held the state Failed and no reason; the reason was only in the log.
        var (_, tracker) = await Execute(Result.Succeeded(), Org, Failure.From(new GenericMessage("the store is down")));

        tracker.Verify(
            t => t.Close(
                Run,
                It.Is<IExecutionStateType>(s => string.Equals(s.Name, "Failed", StringComparison.Ordinal)),
                "Failed",
                It.Is<string?>(message => message != null && message.Contains("could not be read", StringComparison.Ordinal)
                    && message.EndsWith("(PROJECTS-91000)", StringComparison.Ordinal) && !message.Contains("the store is down", StringComparison.Ordinal)),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task ARunWhosePipelinesStateNoOrganizationIsStillBroadcastToItsOwnGroupsWithNone()
    {
        var broadcaster = await Execute(pipelineSucceeds: true, pipelineOrg: null);

        broadcaster.Verify(b => b.BroadcastStatusChange("Nightly", Run, "Running", null, null, It.IsAny<CancellationToken>()), Times.Once);
        broadcaster.Verify(b => b.BroadcastStatusChange("Nightly", Run, "Succeeded", null, null, It.IsAny<CancellationToken>()), Times.Once);
    }
}

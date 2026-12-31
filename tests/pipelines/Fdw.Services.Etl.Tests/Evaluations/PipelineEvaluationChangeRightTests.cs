using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Etl.Evaluations;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Etl.Tests.Evaluations;

/// <summary>FDW-11040: the right to change a pipeline's or a component's evaluations is the right to change the pipeline.</summary>
[Trait("Category", "Security")]
public sealed class PipelineEvaluationChangeRightTests
{
    private static readonly Guid Pipeline = Guid.Parse("11040000-0000-0000-0000-0000000000d1");
    private static readonly Guid Component = Guid.Parse("11040000-0000-0000-0000-0000000000d2");
    private static readonly Guid Tenant = Guid.Parse("11040000-0000-0000-0000-0000000000d3");

    public PipelineEvaluationChangeRightTests()
    {
        // The pipeline types register themselves when their assembly is first used.
        RuntimeHelpers.RunModuleConstructor(typeof(InteractivePipelineType).Module.ModuleHandle);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("Pipeline", true)]
    [InlineData("Pipeline", false)]
    [InlineData("Component", true)]
    [InlineData("Component", false)]
    public async Task TheSubjectIsJudgedByTheRightToChangeItsPipeline(string kind, bool may)
    {
        var changeRight = new Mock<IPipelineChangeRight>(MockBehavior.Strict);
        changeRight.Setup(r => r.MayChange(Pipeline, "judged", It.IsAny<IReadOnlyCollection<string?>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(may ? Result.Succeeded() : Failure.From(new GenericMessage("not a manager")));
        var subject = string.Equals(kind, "Component", StringComparison.Ordinal) ? Component : Pipeline;

        var judged = await Right(changeRight.Object).MayChange(EvaluationSubjectKinds.ByName(kind), subject, TestContext.Current.CancellationToken);

        judged.IsSuccess.ShouldBe(may);
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("Pipeline")]
    [InlineData("Component")]
    public async Task ASubjectTheCallerDoesNotSeeIsRefused(string kind)
    {
        var judged = await Right(new Mock<IPipelineChangeRight>(MockBehavior.Strict).Object)
            .MayChange(EvaluationSubjectKinds.ByName(kind), Guid.CreateVersion7(), TestContext.Current.CancellationToken);

        judged.IsFailure.ShouldBeTrue();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("Pipeline")]
    [InlineData("Component")]
    public async Task ASubjectIsThereWhileAPipelineIsItOrHoldsIt(string kind)
    {
        var right = Right(new Mock<IPipelineChangeRight>(MockBehavior.Strict).Object);
        var subject = string.Equals(kind, "Component", StringComparison.Ordinal) ? Component : Pipeline;

        var there = await right.Exists(EvaluationSubjectKinds.ByName(kind), subject, TestContext.Current.CancellationToken);
        var gone = await right.Exists(EvaluationSubjectKinds.ByName(kind), Guid.CreateVersion7(), TestContext.Current.CancellationToken);

        there.HasSucceeded(out var isThere).ShouldBeTrue(there.CurrentMessage);
        isThere.ShouldBeTrue();
        gone.HasSucceeded(out var isGone).ShouldBeTrue(gone.CurrentMessage);
        isGone.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AFailedReadOfThePipelinesIsNeverASubjectThatIsGone()
    {
        var pipelines = new Mock<IPipelineConfigurationProvider>();
        pipelines.Setup(p => p.Get(It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("the store refused the read")));
        var right = new PipelineEvaluationChangeRight(pipelines.Object, new Mock<IPipelineChangeRight>(MockBehavior.Strict).Object);

        var there = await right.Exists(EvaluationSubjectKinds.ByName("Pipeline"), Pipeline, TestContext.Current.CancellationToken);

        there.IsFailure.ShouldBeTrue();
    }

    [Theory]
    [Trait("Priority", "P0")]
    [InlineData("Interactive", true)]
    [InlineData("Graph", false)]
    public async Task APipelineWithNoOwnerDoesNotBecomeAnotherThanInteractive(string becomes, bool allowed)
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.ActiveTenantId).Returns(Tenant);
        caller.SetupGet(c => c.Permissions).Returns(["workspaces:write"]);
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(caller.Object);
        var owners = new Mock<IWorkspaceResourceOwners>();
        owners.Setup(o => o.Owners(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<WorkspaceResourceOwner>>.Succeeded([]));
        await using var services = new ServiceCollection()
            .AddSingleton(owners.Object)
            .AddSingleton(Mock.Of<IWorkspaceConfigurationProvider>())
            .AddSingleton(Mock.Of<IWorkspaceAccessPolicy>())
            .BuildServiceProvider();
        var right = new PipelineChangeRight(services.GetRequiredService<IServiceScopeFactory>(), accessor.Object);

        var judged = await right.MayChange(Pipeline, "judged", ["Interactive", becomes], TestContext.Current.CancellationToken);

        judged.IsSuccess.ShouldBe(allowed, judged.CurrentMessage);
    }

    // One graph pipeline with one component is what the caller sees.
    private static PipelineEvaluationChangeRight Right(IPipelineChangeRight changeRight)
    {
        var graph = new GraphPipelineConfiguration
        {
            Id = Pipeline,
            Name = "judged",
            Implementation = "Graph",
            Components = [new PipelineComponentConfiguration { Id = Component }],
        };
        var pipelines = new Mock<IPipelineConfigurationProvider>();
        pipelines.Setup(p => p.Get(It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IPipelineImplementationConfiguration>>.Succeeded([graph]));
        return new PipelineEvaluationChangeRight(pipelines.Object, changeRight);
    }
}

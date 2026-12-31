using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Rights;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Content;
using Fdw.Services.Pipelines.Abstractions.Rights;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Etl.Tests.Rights;

/// <summary>FDW-11040: a caller who manages neither side removes nobody's rights, and learns nothing of another tenant's holder.</summary>
[Trait("Category", "Security")]
public sealed class RunRightsRemovalTests
{
    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(true, 403)]
    [InlineData(false, 404)]
    public async Task AManagerOfNeitherSideRemovesNothing(bool sameTenant, int status)
    {
        var holder = new RunRightsHolder(
            RunRightsHolderKinds.Schedule, Guid.CreateVersion7(), sameTenant ? RightsCaller.Tenant : Guid.CreateVersion7(), "nightly", Guid.CreateVersion7(), null, ["Loader"]);
        var contributor = new Mock<IRunRightsHolders>(MockBehavior.Strict);
        contributor.SetupGet(h => h.Kind).Returns(RunRightsHolderKinds.Schedule);
        contributor.Setup(h => h.Holders(It.IsAny<CancellationToken>())).ReturnsAsync(Result<IReadOnlyList<RunRightsHolder>>.Succeeded([holder]));
        var pipelines = new Mock<IPipelineConfigurationProvider>();
        pipelines.Setup(p => p.Get(holder.PipelineId, It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IPipelineImplementationConfiguration>.Succeeded(new GraphPipelineConfiguration { Id = holder.PipelineId, Implementation = "Graph" }));
        var closures = new Mock<IPipelineClosures>();
        closures.Setup(c => c.Of(It.IsAny<IPipelineImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<PipelineClosure>.Succeeded(new PipelineClosure([], [])));
        var right = new Mock<IPipelineChangeRight>();
        right.Setup(r => r.ManagesOwnerOf(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<bool>.Succeeded(false));
        await using var services = new ServiceCollection()
            .AddSingleton(contributor.Object).AddSingleton(pipelines.Object).AddSingleton(closures.Object)
            .BuildServiceProvider();
        var removal = new RunRightsRemoval(services, right.Object, new RightsCaller());

        var removed = await removal.Remove(RunRightsHolderKinds.Schedule, holder.Id, TestContext.Current.CancellationToken);

        removed.IsFailure.ShouldBeTrue("the rights were removed");
        var (answered, _) = ResultHttpStatusMapper.Map(removed, new DefaultHttpContext());
        answered.ShouldBe(status, removed.CurrentMessage);
    }
}

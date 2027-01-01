using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Configuration;
using Fdw.Services.Hosts;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>FDW-11242: a pipeline has a label, so a workspace can take it.</summary>
public sealed class PipelineSubjectLabelSourceTests
{
    [Fact]
    [Trait("Priority", "P0")]
    public async Task ThePipelineIsLabelledByItsName()
    {
        var member = new DomainConfiguration { Id = Guid.CreateVersion7(), Name = "Orders" };
        var records = new Mock<IDomainRecordProvider<DomainConfiguration>>();
        records.Setup(r => r.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<DomainConfiguration>>.Succeeded([member]));
        var source = new PipelineSubjectLabelSource(() => records.Object);

        var labels = await source.Labels([member.Id], TestContext.Current.CancellationToken);

        source.Kind.ShouldBe("Pipeline");
        labels.ShouldHaveSucceeded().ShouldNotBeNull()[member.Id].ShouldBe("Orders");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public void TheRegistrationGivesTheWorkspacesTheLabelSource()
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Services.AddSingleton<IHostPipelineRuns>(new HostPipelineRuns("Fdw.Etl.Server", null, carriesOutRuns: false, takesQueuedRuns: false));

        PipelineTypes.Register(builder, NullLoggerFactory.Instance, force: true).IsSuccess.ShouldBeTrue();

        builder.Services.Any(descriptor => descriptor.ServiceType == typeof(IWorkspaceSubjectLabelSource)).ShouldBeTrue();
    }
}

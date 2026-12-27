using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Execution.AtOnceRecovery;
using Microsoft.Extensions.DependencyInjection;

namespace Fdw.Services.Etl.Tests.Execution.AtOnceRecovery;

/// <summary>The record of a half-done run gives the pipeline Id that the run's execution item holds (FDW-10862).</summary>
public sealed class PipelineHalfDoneRunRecordsTests
{
    private static readonly Guid Tenant = Guid.Parse("22222222-0000-0000-0000-000000000002");
    private static readonly Guid Run = Guid.Parse("11111111-0000-0000-0000-000000000001");

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    [InlineData("44444444-0000-0000-0000-000000000004")]
    [InlineData(null)]
    public async Task TheRecordGivesThePipelineIdOfTheRunsItem(string? pipeline)
    {
        Guid? held = pipeline is null ? null : Guid.Parse(pipeline);
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.State).Returns(ExecutionStateTypes.Running);
        item.SetupGet(i => i.SubjectId).Returns(held);
        var tracker = new Mock<IExecutionTracker>();
        tracker.Setup(t => t.GetItem(Run, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IExecutionItem>.Success(item.Object));
        var gateway = new Mock<IDataGateway>();
        gateway.Setup(g => g.Execute<IEnumerable<EtlPipelineExecutionRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<EtlPipelineExecutionRecord>>.Success([new EtlPipelineExecutionRecord { Id = Run, PipelineName = "Chat", TenantId = Tenant, RunMode = "AtOnce" }]));
        var gateways = new Mock<IDataGatewayProvider>();
        gateways.Setup(provider => provider.ByName(It.IsAny<string>())).Returns(gateway.Object);
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupProperty(a => a.Current);
        await using var services = new ServiceCollection()
            .AddSingleton(gateways.Object).AddSingleton(accessor.Object).AddSingleton(tracker.Object).BuildServiceProvider();

        var read = await new PipelineHalfDoneRunRecords(services.GetRequiredService<IServiceScopeFactory>(), new StatedPipelineRuns("Ops"))
            .Read(Tenant, Run, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldBe(new HalfDoneRunRow(Run, "Chat", held, "AtOnce", true));
    }
}

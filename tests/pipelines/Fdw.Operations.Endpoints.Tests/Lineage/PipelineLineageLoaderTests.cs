using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Operations.Endpoints;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.Logging;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Operations.Endpoints.Tests.Lineage;

/// <summary>
/// Unit tests for <see cref="PipelineLineageLoader"/> — one read through
/// <see cref="IPipelineConfigurationProvider"/>, whose list overload dispatches each row to the
/// implementation it names, projected onto the flat lineage records.
/// </summary>
[Trait("Priority", "P1")]
[Trait("Category", "Etl")]
public class PipelineLineageLoaderTests
{
    private readonly Mock<ILogger> _logger = new();

    public PipelineLineageLoaderTests()
    {
        _logger.Setup(l => l.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
    }

    private void VerifyLogged(LogLevel level, int eventId, Times times) =>
        _logger.Verify(
            l => l.Log(
                level,
                new EventId(eventId),
                It.IsAny<It.IsAnyType>(),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            times);

    private static Mock<IPipelineConfigurationProvider> ProviderReturning(
        Result<IReadOnlyList<IPipelineImplementationConfiguration>> result)
    {
        var provider = new Mock<IPipelineConfigurationProvider>();
        provider.Setup(p => p.Get(It.IsAny<int>(), It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>())).ReturnsAsync(result);
        return provider;
    }

    [Fact]
    public async Task AnImplementationCarryingNoEtlLinkageRendersNodeOnly()
    {
        var provider = ProviderReturning(
            Result<IReadOnlyList<IPipelineImplementationConfiguration>>.Succeeded([new NonEtlPipelineConfiguration { Id = Guid.NewGuid(), Name = "Broken", Implementation = "SomeOtherKind" }]));

        var records = (await PipelineLineageLoader.Read(
            provider.Object, _logger.Object.ForOwner<GetDataSetLineageEndpointBase>(), TestContext.Current.CancellationToken)).ShouldHaveSucceeded();

        records.Count.ShouldBe(1);
        records[0].Name.ShouldBe("Broken");
        records[0].Uses.ShouldBeEmpty();
        VerifyLogged(LogLevel.Debug, 11592, Times.Once());
    }

    private static GraphPipelineConfiguration Whole(Guid id) => new()
    {
        Id = id,
        Name = "Load",
        Implementation = "Graph",
        Components =
        [
            new PipelineComponentConfiguration { Name = "src", ComponentType = "DataSetSource", DataSetName = "Orders" },
            new PipelineComponentConfiguration { Name = "out", ComponentType = "DataSetDestination", DataSetName = "OrderSummary" },
        ],
    };

    [Fact]
    public async Task AGraphPipelineListedAsARecordIsReadWholeSoItsUsesAreKnown()
    {
        var id = Guid.NewGuid();
        var listed = new GraphPipelineConfiguration { Id = id, Name = "Load", Implementation = "Graph" };
        var provider = ProviderReturning(
            Result<IReadOnlyList<IPipelineImplementationConfiguration>>.Succeeded([listed]));
        provider
            .Setup(p => p.Get(id, ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IPipelineImplementationConfiguration>.Succeeded(Whole(id)));

        var records = (await PipelineLineageLoader.Read(provider.Object, _logger.Object.ForOwner<GetDataSetLineageEndpointBase>(), TestContext.Current.CancellationToken)).ShouldHaveSucceeded();

        records.Count.ShouldBe(1);
        records[0].DataSetsRead.ShouldBe(["Orders"]);
        records[0].DataSetsWritten.ShouldBe(["OrderSummary"]);
    }

    [Fact]
    public async Task AFailedWholeReadOfOnePipelineFailsTheReadInsteadOfDrawingItWithNoLines()
    {
        var id = Guid.NewGuid();
        var listed = new GraphPipelineConfiguration { Id = id, Name = "Load", Implementation = "Graph" };
        var provider = ProviderReturning(
            Result<IReadOnlyList<IPipelineImplementationConfiguration>>.Succeeded([listed]));
        provider
            .Setup(p => p.Get(id, ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("steps failed")));

        var read = await PipelineLineageLoader.Read(provider.Object, _logger.Object.ForOwner<PipelineLineageLoaderTests>(), TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task NoConfiguredPipelinesReturnsEmptyListWithoutThrow()
    {
        var provider = ProviderReturning(
            Result<IReadOnlyList<IPipelineImplementationConfiguration>>.Succeeded([]));

        var records = (await PipelineLineageLoader.Read(
            provider.Object, _logger.Object.ForOwner<GetDataSetLineageEndpointBase>(), TestContext.Current.CancellationToken)).ShouldHaveSucceeded();

        records.ShouldBeEmpty();
    }

    [Fact]
    public async Task AFailedReadIsPassedUpAndIsNoEmptyList()
    {
        var provider = ProviderReturning(
            Failure.From(new GenericMessage("list failed")));

        var read = await PipelineLineageLoader.Read(
            provider.Object, _logger.Object.ForOwner<GetDataSetLineageEndpointBase>(), TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.CurrentMessage.ShouldBe("list failed");
    }

    // FDW-7829: a cancel is not a failed read. It passes up as the cancel and is never answered as "no pipelines".
    [Fact]
    public async Task ACancelledReadIsPassedUpAsTheCancel()
    {
        var provider = ProviderReturning(
            Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<IReadOnlyList<IPipelineImplementationConfiguration>>());

        var read = await PipelineLineageLoader.Read(
            provider.Object, _logger.Object.ForOwner<GetDataSetLineageEndpointBase>(), TestContext.Current.CancellationToken);

        read.IsCancelled.ShouldBeTrue();
    }
}

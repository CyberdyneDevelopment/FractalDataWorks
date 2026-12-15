using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Tests.Search;
using Fdw.Services.Pipelines;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>FDW-8428: the tenant a pipeline belongs to is read from its current row, through the caller's own view of the store, and nothing is guessed for one that is missing.</summary>
public sealed class PipelineTenantsTests
{
    private static readonly Guid Pipeline = Guid.Parse("0e000000-0000-0000-0000-00000000000e");
    private static readonly Guid Global = Guid.Parse("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF");
    private static readonly Guid TenantB = Guid.Parse("0b000000-0000-0000-0000-00000000000b");

    private static PipelineTenants Reading(IConfigurationGatewayProvider gateways) => new(gateways, "Store", NullLogger<PipelineTenants>.Instance);

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    [InlineData("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF")]
    [InlineData("0b000000-0000-0000-0000-00000000000b")]
    public async Task ThePipelinesTenantIsTheTenantColumnOfItsCurrentRow(string tenant)
    {
        var store = new InMemoryConfigurationStore().Holds("Pipeline",
        [
            InMemoryConfigurationStore.Row(("RowId", 1), ("Id", Guid.NewGuid()), ("TenantId", TenantB)),
            InMemoryConfigurationStore.Row(("RowId", 2), ("Id", Pipeline), ("TenantId", Guid.Parse(tenant))),
        ]);

        var read = await Reading(store.Gateways).Of(Pipeline, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldBe(Guid.Parse(tenant));
        store.Queries.ShouldHaveSingleItem().ShouldBe("Pipeline");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task APipelineTheViewHoldsNoRowOfIsNotFoundAndNoTenantIsAssumedForIt()
    {
        var store = new InMemoryConfigurationStore().Holds("Pipeline", [InMemoryConfigurationStore.Row(("RowId", 1), ("Id", Guid.NewGuid()), ("TenantId", Global))]);

        var read = await Reading(store.Gateways).Of(Pipeline, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.Messages[^1].Code.ShouldBe("PIPELINES-30832");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARowThatIsNoLongerCurrentIsNotTheTenantOfThePipeline()
    {
        var store = new InMemoryConfigurationStore().Holds("Pipeline",
            [InMemoryConfigurationStore.Row(("RowId", 1), ("Id", Pipeline), ("TenantId", Global), ("IsCurrent", false))]);

        var read = await Reading(store.Gateways).Of(Pipeline, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.Messages[^1].Code.ShouldBe("PIPELINES-30832");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ARowThatStatesNoTenantIsAFailureNotTheCallersTenant()
    {
        var store = new InMemoryConfigurationStore().Holds("Pipeline", [InMemoryConfigurationStore.Row(("RowId", 1), ("Id", Pipeline), ("TenantId", null))]);

        var read = await Reading(store.Gateways).Of(Pipeline, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.Messages[^1].Code.ShouldBe("PIPELINES-91007");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task ATenantThatIsNoIdentifierIsAFailure()
    {
        var store = new InMemoryConfigurationStore().Holds("Pipeline", [InMemoryConfigurationStore.Row(("RowId", 1), ("Id", Pipeline), ("TenantId", "not an id"))]);

        var read = await Reading(store.Gateways).Of(Pipeline, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.Messages[^1].Code.ShouldBe("PIPELINES-91008");
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task AReadThatFailsIsPassedUpAsItFailedNeverAsAPipelineThatIsNotThere()
    {
        var failure = new GenericMessage("the configuration store is away");
        var gateway = new Mock<IConfigurationGateway>();
        gateway
            .Setup(g => g.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<Dictionary<string, object?>>>.Failure(failure));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.SetupGet(p => p.KeyChunkSize).Returns(1000);
        gateways.Setup(p => p.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(gateway.Object));

        var read = await Reading(gateways.Object).Of(Pipeline, TestContext.Current.CancellationToken);

        read.IsFailure.ShouldBeTrue();
        read.Messages.ShouldContain(message => message.Message == failure.Message);
        read.Messages.ShouldNotContain(message => message.Code == "PIPELINES-30832");
    }
}

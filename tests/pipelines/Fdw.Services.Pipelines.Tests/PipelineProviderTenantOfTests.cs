using System;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Tests.Search;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Results;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>
/// <c>DomainConfigurationProviderBase.TenantOf</c> (FDW-8979), run on the pipeline provider over the in-memory configuration store: a member's tenant is the tenant column of its
/// current row, and a missing row or a row with no tenant is a failure with its own code, never a tenant made up.
/// </summary>
public sealed class PipelineProviderTenantOfTests
{
    private static readonly Guid Pipeline = Guid.Parse("0e000000-0000-0000-0000-00000000000e");
    private static readonly Guid Tenant = Guid.Parse("0b000000-0000-0000-0000-00000000000b");

    private static PipelineServiceConfigurationProvider Provider(InMemoryConfigurationStore store) =>
        new(NullLogger<PipelineServiceConfigurationProvider>.Instance, store.Gateways, "Store", "pipe", "Pipeline", new UnavailablePlacement(),
            Mock.Of<IDescriptionWriter>(), Mock.Of<IDescriptionReader>(), Mock.Of<IDescriptionQueries>(), [], new UnavailableAppLinks(),
            new Mock<IPipelineChangeRight>(MockBehavior.Strict).Object, new Mock<IRunContentSaveGate>(MockBehavior.Strict).Object);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheTenantIsTheTenantColumnOfTheCurrentRow()
    {
        var store = new InMemoryConfigurationStore().Holds("Pipeline", [InMemoryConfigurationStore.Row(("RowId", 1), ("Id", Pipeline), ("TenantId", Tenant))]);

        var read = await Provider(store).TenantOf(Pipeline, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.ShouldHaveSucceeded().ShouldBe(Tenant);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public async Task ARowThatStatesNoTenantIsUnavailableNotATenantMadeUp()
    {
        var store = new InMemoryConfigurationStore().Holds("Pipeline", [InMemoryConfigurationStore.Row(("RowId", 1), ("Id", Pipeline), ("TenantId", null))]);

        var read = await Provider(store).TenantOf(Pipeline, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeFalse();
        read.Code.ShouldBeSameAs(ServicesResultCodes.ByName("CitedMemberTenantUnavailable"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public async Task AMemberNoCurrentRowHoldsIsNotFoundAndNoTenantIsAssumed()
    {
        var store = new InMemoryConfigurationStore().Holds("Pipeline", [InMemoryConfigurationStore.Row(("RowId", 1), ("Id", Guid.NewGuid()), ("TenantId", Tenant))]);

        var read = await Provider(store).TenantOf(Pipeline, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeFalse();
        read.Code.ShouldBeSameAs(ServicesResultCodes.ByName("CitedMemberTenantNotStated"));
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Validation")]
    public async Task ARowWhoseTenantIsNotAnIdentifierIsUnavailableAndTheStoredValueIsNotInTheRefusal()
    {
        const string stored = "not-an-identifier-0451";
        var store = new InMemoryConfigurationStore().Holds("Pipeline", [InMemoryConfigurationStore.Row(("RowId", 1), ("Id", Pipeline), ("TenantId", stored))]);

        var read = await Provider(store).TenantOf(Pipeline, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeFalse();
        read.Code.ShouldBeSameAs(ServicesResultCodes.ByName("CitedMemberTenantUnavailable"));
        read.CurrentMessage.ShouldNotBeNull("the refusal states no message").ShouldNotContain(stored);
    }
}

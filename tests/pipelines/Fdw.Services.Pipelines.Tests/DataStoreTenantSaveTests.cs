using System;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Connections;
using Fdw.Services.Data.Configuration;
using Fdw.Services.Pipelines.Tests.TestSupport;
using Fdw.Tests.Shared;
using Shouldly;
using Xunit;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>FDW-10949: a data store is read and written by name among the rows of the tenant of a system context.</summary>
public sealed class DataStoreTenantSaveTests() : TenantSaveTestsBase<IDataStoreImplementationConfiguration, DataStoreDomainConfiguration>(StoredDataStores.Domain)
{
    private const string Name = "warehouse";

    private static readonly Guid Acme = Guid.Parse("10949000-0000-0000-0000-0000000000a1");
    private static readonly Guid Beta = Guid.Parse("10949000-0000-0000-0000-0000000000b2");
    private static readonly Guid AcmeStore = Guid.Parse("10949000-0000-0000-0000-000000000001");
    private static readonly Guid BetaStore = Guid.Parse("10949000-0000-0000-0000-000000000002");

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AReadByANameTwoTenantsHaveFindsTheTenantsOwn()
    {
        var read = await Read((Row(AcmeStore), Acme), (Row(BetaStore), Beta));

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldNotBeNull().Id.ShouldBe(AcmeStore);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AReadByANameOnlyAnotherTenantHasFindsNothing()
    {
        var read = await Read((Row(BetaStore), Beta));

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value.ShouldBeNull();
    }

    private protected override DomainConfigurationProviderBase<IDataStoreImplementationConfiguration, DataStoreDomainConfiguration> Provider(
        TenantRows<DataStoreDomainConfiguration> rows)
        => StoredDataStores.Over(rows);

    private protected override IDataStoreImplementationConfiguration Record() => new DataStoreImplementationConfiguration { ConnectionId = Guid.CreateVersion7() };

    private static DataStoreDomainConfiguration Row(Guid id) => StoredDataStores.Row(id, Name, Guid.CreateVersion7());

    private static Task<IGenericResult<IDataStoreImplementationConfiguration>> Read(params (DataStoreDomainConfiguration Row, Guid Tenant)[] rows)
        => StoredDataStores.Readable(TenantRows<DataStoreDomainConfiguration>.UnderASystemContextOf(Acme, StoredDataStores.Domain, rows))
            .Get(Name, TestContext.Current.CancellationToken);
}

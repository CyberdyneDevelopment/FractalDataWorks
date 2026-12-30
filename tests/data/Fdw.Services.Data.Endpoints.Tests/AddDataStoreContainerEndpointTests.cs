using System;
using System.Collections.Generic;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// Unit tests for the pure request-mapping logic in <see cref="AddDataStoreContainerEndpointBase"/> --
/// field construction and container-key resolution. Exercised directly, bypassing DataStoreConfigurationProvider
/// (sealed, so it cannot be mocked and is never invoked here).
/// </summary>
[Trait("Priority", "P1")]
[Trait("Category", "Configuration")]
public class AddDataStoreContainerEndpointTests
{
    private sealed class Endpoint : AddDataStoreContainerEndpointBase
    {
        // Never calls Create(), the only method that touches _dataStoreProvider, so a gateway
        // provider that resolves nothing real is enough to satisfy the constructor.
        public Endpoint() : base(
            NullLogger<AddDataStoreContainerEndpointBase>.Instance,
            new DataStoreConfigurationProvider(
                NullLogger<DataStoreConfigurationProvider>.Instance,
                Mock.Of<IConfigurationGatewayProvider>(),
                "TestStore", "dbo", "DataStore",
                new Fdw.Services.Configuration.UnavailablePlacement(),
                Mock.Of<Fdw.Services.Authentication.Abstractions.Security.IAuthenticationContextAccessor>(), Mock.Of<Fdw.Services.Multitenancy.Abstractions.ICrossTenantChangePolicy>(),
                new Mock<Fdw.Services.Descriptions.IDescriptionWriter>(MockBehavior.Strict).Object,
                new Mock<Fdw.Services.Descriptions.Abstractions.IDescriptionReader>(MockBehavior.Strict).Object,
                new Mock<Fdw.Services.Descriptions.IDescriptionQueries>(MockBehavior.Strict).Object,
                new System.Lazy<Fdw.Services.Abstractions.ICitedConfigurations>(() => Moq.Mock.Of<Fdw.Services.Abstractions.ICitedConfigurations>()), new System.Lazy<Fdw.Services.Connections.Abstractions.IConnectionPurposeGate>(() => Moq.Mock.Of<Fdw.Services.Connections.Abstractions.IConnectionPurposeGate>())),
            Mock.Of<Fdw.Services.Connections.Abstractions.IConnectionConfigurationProvider>())
        {
        }

        public static List<DataContainerFieldConfiguration> CallBuildFields(
            IEnumerable<CreateDataStoreContainerFieldRequest> fields) => BuildFields(fields);

        public Result<List<DataContainerKeyConfiguration>> CallBuildKeys(
            AddDataStoreContainerRequest request, DataContainerConfiguration container, IDataStoreImplementationConfiguration store) =>
            BuildKeys(request, container, store);

        public static List<string> CallKeyFieldNames(DataContainerConfiguration container, string keyTypeId) =>
            KeyFieldNames(container, keyTypeId);
    }

    private static DataStoreImplementationConfiguration EmptyStore() => new()
    {
        Name = "TestStore",
        Domain = "DataStore",
        Implementation = "MsSql",
        Paths = [],
    };

    [Fact]
    public void BuildFieldsAssignsIdAndMapsLengthFacets()
    {
        var request = new List<CreateDataStoreContainerFieldRequest>
        {
            new() { Name = "Amount", DataType = "Decimal", MaxLength = null, Precision = 18, Scale = 2 },
        };

        var fields = Endpoint.CallBuildFields(request);

        fields.Count.ShouldBe(1);
        fields[0].Id.ShouldNotBe(Guid.Empty);
        fields[0].Precision.ShouldBe(18);
        fields[0].Scale.ShouldBe(2);
    }

    [Fact]
    public void BuildKeysFailsOnUnknownKeyType()
    {
        var container = new DataContainerConfiguration { Name = "Orders", Fields = [] };
        var request = new AddDataStoreContainerRequest
        {
            Name = "TestStore",
            Keys = [new CreateDataStoreContainerKeyRequest { Id = Guid.CreateVersion7(), Name = "PK_Orders", TypeId = "NotAKeyType" }],
        };

        var result = new Endpoint().CallBuildKeys(request, container, EmptyStore());

        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    public void BuildKeysFailsWhenForeignKeyOmitsReference()
    {
        var container = new DataContainerConfiguration { Name = "Orders", Fields = [] };
        var request = new AddDataStoreContainerRequest
        {
            Name = "TestStore",
            Keys = [new CreateDataStoreContainerKeyRequest { Id = Guid.CreateVersion7(), Name = "FK_Customer", TypeId = "Foreign" }],
        };

        var result = new Endpoint().CallBuildKeys(request, container, EmptyStore());

        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    public void BuildKeysFailsWhenKeyFieldNameIsNotOnTheContainer()
    {
        var container = new DataContainerConfiguration { Name = "Orders", Fields = [] };
        var request = new AddDataStoreContainerRequest
        {
            Name = "TestStore",
            Keys =
            [
                new CreateDataStoreContainerKeyRequest
                {
                    Id = Guid.CreateVersion7(),
                    Name = "PK_Orders",
                    TypeId = "Surrogate",
                    KeyFields = [new CreateDataStoreContainerKeyFieldRequest { FieldName = "DoesNotExist", Ordinal = 0 }],
                },
            ],
        };

        var result = new Endpoint().CallBuildKeys(request, container, EmptyStore());

        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    public void BuildKeysFailsWhenTheReferencedKeyIsHeldByNoContainerOfTheStore()
    {
        var idField = new DataContainerFieldConfiguration { Id = Guid.CreateVersion7(), Name = "CustomerId" };
        var container = new DataContainerConfiguration { Name = "Orders", Fields = [idField] };
        var request = new AddDataStoreContainerRequest
        {
            Name = "TestStore",
            Keys =
            [
                new CreateDataStoreContainerKeyRequest
                {
                    Id = Guid.CreateVersion7(),
                    Name = "FK_Customer",
                    TypeId = "Foreign",
                    ReferencedKeyId = Guid.CreateVersion7(),
                    KeyFields = [new CreateDataStoreContainerKeyFieldRequest { FieldName = "CustomerId", Ordinal = 0 }],
                },
            ],
        };

        var result = new Endpoint().CallBuildKeys(request, container, EmptyStore());

        result.HasSucceeded(out _).ShouldBeFalse();
    }

    [Fact]
    public void BuildKeysRefusesAKeyThatStatesNoId()
    {
        var container = new DataContainerConfiguration { Name = "Orders", Fields = [new DataContainerFieldConfiguration { Id = Guid.CreateVersion7(), Name = "OrderId" }] };
        var request = new AddDataStoreContainerRequest
        {
            Name = "TestStore",
            Keys = [new CreateDataStoreContainerKeyRequest { Name = "PK_Orders", TypeId = "Surrogate", KeyFields = [new CreateDataStoreContainerKeyFieldRequest { FieldName = "OrderId", Ordinal = 0 }] }],
        };

        var result = new Endpoint().CallBuildKeys(request, container, EmptyStore());

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("PK_Orders");
    }

    [Fact]
    public void BuildKeysRefusesAForeignKeyThatStatesNoReferencedKeyId()
    {
        var container = new DataContainerConfiguration { Name = "Orders", Fields = [] };
        var request = new AddDataStoreContainerRequest
        {
            Name = "TestStore",
            Keys = [new CreateDataStoreContainerKeyRequest { Id = Guid.CreateVersion7(), Name = "FK_Customer", TypeId = "Foreign", ReferencedKeyId = Guid.Empty }],
        };

        var result = new Endpoint().CallBuildKeys(request, container, EmptyStore());

        result.IsSuccess.ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("FK_Customer");
    }

    [Fact]
    public void BuildKeysResolvesSurrogateKeyFieldByName()
    {
        var idField = new DataContainerFieldConfiguration { Id = Guid.CreateVersion7(), Name = "OrderId" };
        var container = new DataContainerConfiguration { Name = "Orders", Fields = [idField] };
        var request = new AddDataStoreContainerRequest
        {
            Name = "TestStore",
            Keys =
            [
                new CreateDataStoreContainerKeyRequest
                {
                    Id = Guid.Parse("11111111-0000-0000-0000-000000000001"),
                    Name = "PK_Orders",
                    TypeId = "Surrogate",
                    KeyFields = [new CreateDataStoreContainerKeyFieldRequest { FieldName = "OrderId", Ordinal = 0 }],
                },
            ],
        };

        var result = new Endpoint().CallBuildKeys(request, container, EmptyStore());

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue!.Count.ShouldBe(1);
        resultValue![0].Id.ShouldBe(Guid.Parse("11111111-0000-0000-0000-000000000001"));
        resultValue![0].KeyFields.Count.ShouldBe(1);
        resultValue![0].KeyFields[0].DataContainerFieldId.ShouldBe(idField.Id);
        // data.DataContainerKeyField.KeyType is NOT NULL (FDW-853): a key field must carry its
        // owning key's type, not just the field it names.
        resultValue![0].KeyFields[0].KeyType.ShouldBe("Surrogate");
    }

    [Fact]
    public void BuildKeysResolvesForeignKeyReferenceWithinTheSameStore()
    {
        var customerIdField = new DataContainerFieldConfiguration { Id = Guid.CreateVersion7(), Name = "Id" };
        var customerKey = new DataContainerKeyConfiguration { Id = Guid.CreateVersion7(), Name = "PK_Customers", TypeId = "PrimaryKey" };
        var customersContainer = new DataContainerConfiguration
        {
            Name = "Customers",
            Fields = [customerIdField],
            Keys = [customerKey],
        };

        var fkField = new DataContainerFieldConfiguration { Id = Guid.CreateVersion7(), Name = "CustomerId" };
        var ordersContainer = new DataContainerConfiguration { Name = "Orders", Fields = [fkField] };

        var store = EmptyStore();
        store.Paths = [new DataPathConfiguration { Name = "dbo", PathValue = "dbo", Containers = [customersContainer] }];

        var request = new AddDataStoreContainerRequest
        {
            Name = "TestStore",
            Keys =
            [
                new CreateDataStoreContainerKeyRequest
                {
                    Id = Guid.CreateVersion7(),
                    Name = "FK_Customer",
                    TypeId = "Foreign",
                    ReferencedKeyId = customerKey.Id,
                    KeyFields = [new CreateDataStoreContainerKeyFieldRequest { FieldName = "CustomerId", Ordinal = 0 }],
                },
            ],
        };

        var result = new Endpoint().CallBuildKeys(request, ordersContainer, store);

        result.HasSucceeded(out var resultValue).ShouldBeTrue();
        resultValue![0].ReferencedKeyId.ShouldBe(customerKey.Id);
    }

    // A store whose paths "spglobal" and "tmp" each hold a container named Reference, each with a key named PK_Reference of its own (FDW-8880).
    private static (DataStoreImplementationConfiguration Store, DataContainerKeyConfiguration SpglobalKey, DataContainerKeyConfiguration TmpKey) StoreWithReferenceInTwoPaths()
    {
        var spglobalKey = new DataContainerKeyConfiguration { Id = Guid.CreateVersion7(), Name = "PK_Reference", TypeId = "PrimaryKey" };
        var tmpKey = new DataContainerKeyConfiguration { Id = Guid.CreateVersion7(), Name = "PK_Reference", TypeId = "PrimaryKey" };
        var store = EmptyStore();
        store.Paths =
        [
            new DataPathConfiguration { Name = "spglobal", PathValue = "spglobal", Containers = [new DataContainerConfiguration { Name = "Reference", Keys = [spglobalKey] }] },
            new DataPathConfiguration { Name = "tmp", PathValue = "tmp", Containers = [new DataContainerConfiguration { Name = "Reference", Keys = [tmpKey] }] },
        ];
        return (store, spglobalKey, tmpKey);
    }

    private static AddDataStoreContainerRequest ForeignKeyToReference(Guid referencedKeyId) => new()
    {
        Name = "TestStore",
        Keys =
        [
            new CreateDataStoreContainerKeyRequest
            {
                Id = Guid.CreateVersion7(),
                Name = "FK_Reference",
                TypeId = "Foreign",
                ReferencedKeyId = referencedKeyId,
                KeyFields = [new CreateDataStoreContainerKeyFieldRequest { FieldName = "ReferenceId", Ordinal = 0 }],
            },
        ],
    };

    [Fact]
    public void BuildKeysFindsAForeignKeysContainerByTheKeyIdWhenTwoPathsHoldTheSameName()
    {
        var (store, spglobalKey, tmpKey) = StoreWithReferenceInTwoPaths();
        var orders = new DataContainerConfiguration { Name = "Orders", Fields = [new DataContainerFieldConfiguration { Id = Guid.CreateVersion7(), Name = "ReferenceId" }] };

        var toTmp = new Endpoint().CallBuildKeys(ForeignKeyToReference(tmpKey.Id), orders, store);
        var toSpglobal = new Endpoint().CallBuildKeys(ForeignKeyToReference(spglobalKey.Id), orders, store);

        toTmp.IsSuccess.ShouldBeTrue(toTmp.CurrentMessage);
        toTmp.ShouldHaveSucceeded()[0].ReferencedKeyId.ShouldBe(tmpKey.Id);
        toSpglobal.IsSuccess.ShouldBeTrue(toSpglobal.CurrentMessage);
        toSpglobal.ShouldHaveSucceeded()[0].ReferencedKeyId.ShouldBe(spglobalKey.Id);
    }

    [Fact]
    public void KeyFieldNamesReturnsOnlyTheRequestedKeyType()
    {
        var surrogateField = new DataContainerFieldConfiguration { Id = Guid.CreateVersion7(), Name = "SurrogateId" };
        var naturalField = new DataContainerFieldConfiguration { Id = Guid.CreateVersion7(), Name = "OrderNumber" };
        var container = new DataContainerConfiguration
        {
            Name = "Orders",
            Fields = [surrogateField, naturalField],
            Keys =
            [
                new DataContainerKeyConfiguration
                {
                    Name = "PK_Orders",
                    TypeId = "Surrogate",
                    KeyFields = [new DataContainerKeyFieldConfiguration { DataContainerFieldId = surrogateField.Id }],
                },
                new DataContainerKeyConfiguration
                {
                    Name = "UX_Orders_OrderNumber",
                    TypeId = "Natural",
                    KeyFields = [new DataContainerKeyFieldConfiguration { DataContainerFieldId = naturalField.Id }],
                },
            ],
        };

        Endpoint.CallKeyFieldNames(container, "Surrogate").ShouldBe(["SurrogateId"]);
        Endpoint.CallKeyFieldNames(container, "Natural").ShouldBe(["OrderNumber"]);
    }
}

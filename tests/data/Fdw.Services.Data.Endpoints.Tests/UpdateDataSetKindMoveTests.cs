using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Clients.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>
/// Changing sources through <c>PATCH /datasets/{name}</c> moves a data set between kinds, up as sources are added (FDW-6806) and back as they
/// fall (FDW-6807): what the request removes is applied before the move, and everything left behind is refused in one answer. The data sets
/// are unions, so no join is needed. The providers are stand-ins, so what is asserted is what is handed to be saved.
/// </summary>
public sealed class UpdateDataSetKindMoveTests
{
    private static readonly Guid DataSetId = Guid.Parse("68070000-0000-0000-0000-000000000001");
    private static readonly Guid SalesId = Guid.Parse("68070000-0000-0000-0000-000000000002");
    private static readonly Guid CrmId = Guid.Parse("68070000-0000-0000-0000-000000000003");

    private readonly Mock<IDataSetConfigurationProvider> _dataSets = new();
    private IDataSetImplementationConfiguration? _saved;

    private sealed class Route(IDataSetConfigurationProvider dataSets, ICategoryConfigurationProvider categories, IDataStoreConfigurationProvider stores)
        : UpdateDataSetEndpointBase(NullLogger<UpdateDataSetEndpointBase>.Instance, dataSets, categories, stores)
    {
        public Task<Result<DataSetDetailResponse>> Patch(UpdateDataSetRequest request) => SaveUpdatedDataSet(request, CancellationToken.None);
    }

    [Theory]
    [Trait("Category", "DataSets.FDW6807")]
    [InlineData("Compound")]
    [InlineData("Federated")]
    public async Task DownToOneSourceTheDataSetIsSimpleAgainKeepingWhatStays(string stored)
    {
        var dataSet = string.Equals(stored, "Compound", StringComparison.Ordinal)
            ? (IDataSetImplementationConfiguration)Compound(Source("Orders", "Sales"), Source("Customers", "Sales"))
            : Federated(null, Source("Orders", "Sales"), Source("Customers", "Crm"));

        var patched = await Patch(dataSet, new UpdateDataSetRequest { Name = "Sales", Sources = [Kept("Orders", "Sales")], SourceCombination = string.Empty });

        patched.HasSucceeded(out _).ShouldBeTrue(patched.CurrentMessage);
        var simple = _saved.ShouldBeOfType<SimpleDataSetConfiguration>();
        simple.Id.ShouldBe(DataSetId);
        simple.Sources.ShouldHaveSingleItem().SourceName.ShouldBe("Orders");
        simple.Fields.ShouldHaveSingleItem().Name.ShouldBe("Id");
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public async Task DownToOneSourceWithTheStatementLeftBehindIsRefusedListingItAndNothingIsSaved()
    {
        var patched = await Patch(
            Compound(Source("Orders", "Sales"), Source("Customers", "Sales")),
            new UpdateDataSetRequest { Name = "Sales", Sources = [Kept("Orders", "Sales")] });

        patched.IsFailure.ShouldBeTrue();
        patched.Code!.Code.ShouldBe("DATASETS-20042");
        patched.CurrentMessage.ShouldNotBeNull().ShouldContain("sourceCombination 'Union'");
        _saved.ShouldBeNull();
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public async Task AFederatedDataSetWhoseRestIsInOneStoreIsCompoundWhenTheStrategyIsRemoved()
    {
        var patched = await Patch(
            Federated("Parallel", Source("Orders", "Sales"), Source("Customers", "Sales"), Source("Regions", "Crm")),
            new UpdateDataSetRequest
            {
                Name = "Sales",
                Sources = [Kept("Orders", "Sales"), Kept("Customers", "Sales")],
                FederationStrategy = string.Empty,
                FederationOptions = [],
            });

        patched.HasSucceeded(out _).ShouldBeTrue(patched.CurrentMessage);
        var compound = _saved.ShouldBeOfType<CompoundDataSetConfiguration>();
        compound.SourceCombination.ShouldBe("Union");
        compound.Sources.Select(source => source.SourceName).ShouldBe(["Orders", "Customers"]);
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public async Task AFederatedStrategyLeftBehindIsRefusedListingItAndNothingIsSaved()
    {
        var patched = await Patch(
            Federated("Parallel", Source("Orders", "Sales"), Source("Customers", "Sales"), Source("Regions", "Crm")),
            new UpdateDataSetRequest { Name = "Sales", Sources = [Kept("Orders", "Sales"), Kept("Customers", "Sales")] });

        patched.IsFailure.ShouldBeTrue();
        patched.Code!.Code.ShouldBe("DATASETS-20042");
        patched.CurrentMessage.ShouldNotBeNull().ShouldContain("federationStrategy 'Parallel'");
        _saved.ShouldBeNull();
    }

    [Theory]
    [Trait("Category", "DataSets.FDW6807")]
    [InlineData("Compound", "Crm", "Federated")]
    [InlineData("Federated", "Sales", "Compound")]
    public async Task AChangeOfStoreAmongTheSourcesMovesTheDataSetBothWays(string stored, string store, string expected)
    {
        var dataSet = string.Equals(stored, "Compound", StringComparison.Ordinal)
            ? (IDataSetImplementationConfiguration)Compound(Source("Orders", "Sales"), Source("Customers", "Sales"))
            : Federated(null, Source("Orders", "Sales"), Source("Customers", "Crm"));

        var patched = await Patch(dataSet, new UpdateDataSetRequest { Name = "Sales", Sources = [Kept("Orders", "Sales"), Kept("Customers", store)] });

        patched.HasSucceeded(out _).ShouldBeTrue(patched.CurrentMessage);
        var saved = _saved.ShouldNotBeNull();
        saved.Implementation.ShouldBe(expected);
        saved.Id.ShouldBe(DataSetId);
        saved.ShouldBeAssignableTo<IJoinedDataSetConfiguration>().ShouldNotBeNull().SourceCombination.ShouldBe("Union");
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public async Task AStoredStrategyAndOptionValuesGoDownToSimpleInOnePatch()
    {
        var stored = Federated("Parallel", Source("Orders", "Sales"), Source("Customers", "Crm"));
        stored.FederationOptions = [new DataSetFederationOptionConfiguration { OptionName = "MaxParallelReads", OptionValue = "2" }];

        var patched = await Patch(stored, new UpdateDataSetRequest
        {
            Name = "Sales",
            Sources = [Kept("Orders", "Sales")],
            SourceCombination = string.Empty,
            FederationStrategy = string.Empty,
            FederationOptions = [],
        });

        patched.HasSucceeded(out _).ShouldBeTrue(patched.CurrentMessage);
        _saved.ShouldBeOfType<SimpleDataSetConfiguration>().Sources.ShouldHaveSingleItem().SourceName.ShouldBe("Orders");
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public async Task OneRefusalListsEveryPartLeftBehindAtOnce()
    {
        var stored = Federated("Parallel", Source("Orders", "Sales"), Source("Customers", "Crm"));
        stored.FederationOptions = [new DataSetFederationOptionConfiguration { OptionName = "MaxParallelReads", OptionValue = "2" }];
        stored.Joins = [new DataSetJoinConfiguration { LeftSourceName = "Orders", RightSourceName = "Customers", JoinType = "Left", Ordinal = 1 }];
        stored.Fields.Add(new DataSetFieldConfiguration { Name = "Region" });
        stored.Sources[1].Mappings.Add(new DataSetFieldMappingConfiguration { LogicalFieldName = "Region", PhysicalFieldName = "Region" });

        var patched = await Patch(stored, new UpdateDataSetRequest { Name = "Sales", Sources = [Kept("Orders", "Sales")] });

        patched.IsFailure.ShouldBeTrue();
        patched.Code!.Code.ShouldBe("DATASETS-20042");
        var message = patched.CurrentMessage.ShouldNotBeNull();
        message.ShouldContain("the join of Orders and Customers (Left)");
        message.ShouldContain("sourceCombination 'Union'");
        message.ShouldContain("federationStrategy 'Parallel'");
        message.ShouldContain("MaxParallelReads = 2");
        message.ShouldContain("field 'Region'");
        _saved.ShouldBeNull();
    }

    [Theory]
    [Trait("Category", "DataSets.FDW6807")]
    [InlineData("Sales", "Compound")]
    [InlineData("Crm", "Federated")]
    public async Task AddingASourceMovesASimpleDataSetUp(string store, string expected)
    {
        var patched = await Patch(Simple(), new UpdateDataSetRequest
        {
            Name = "Sales",
            Sources = [Kept("Orders", "Sales"), Added("Customers", store)],
            SourceCombination = "Union",
        });

        patched.HasSucceeded(out _).ShouldBeTrue(patched.CurrentMessage);
        var saved = _saved.ShouldNotBeNull();
        saved.Implementation.ShouldBe(expected);
        saved.Id.ShouldBe(DataSetId);
        saved.Sources.Select(source => source.SourceName).ShouldBe(["Orders", "Customers"]);
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public async Task StoredAggregatesAreListedOnTheWayUpAndRemovedByAnEmptyList()
    {
        var stored = Simple();
        stored.Aggregates = [new DataSetAggregateConfiguration { AggregateColumnName = "Total" }];
        var request = new UpdateDataSetRequest
        {
            Name = "Sales",
            Sources = [Kept("Orders", "Sales"), Added("Customers", "Sales")],
            SourceCombination = "Union",
        };

        var refused = await Patch(stored, request);

        refused.IsFailure.ShouldBeTrue();
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain("aggregates: []");
        _saved.ShouldBeNull();

        request.Aggregates = [];
        var patched = await Patch(stored, request);

        patched.HasSucceeded(out _).ShouldBeTrue(patched.CurrentMessage);
        _saved.ShouldBeOfType<CompoundDataSetConfiguration>();
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6807")]
    public async Task AStrategyThatDoesNotExistIsRefusedAndNothingIsSaved()
    {
        var patched = await Patch(Simple(), new UpdateDataSetRequest
        {
            Name = "Sales",
            Sources = [Kept("Orders", "Sales"), Added("Customers", "Crm")],
            SourceCombination = "Union",
            FederationStrategy = "NoSuchStrategy",
        });

        patched.IsFailure.ShouldBeTrue();
        patched.Code!.Code.ShouldBe("DATASETS-20003");
        _saved.ShouldBeNull();
    }

    private static SimpleDataSetConfiguration Simple() => new()
    {
        Id = DataSetId,
        Name = "Sales",
        Implementation = "Simple",
        Fields = [new DataSetFieldConfiguration { Name = "Id" }],
        Sources = [Source("Orders", "Sales")],
    };

    private Task<Result<DataSetDetailResponse>> Patch(IDataSetImplementationConfiguration stored, UpdateDataSetRequest request)
    {
        _dataSets
            .Setup(p => p.Get(stored.Name, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataSetImplementationConfiguration>.Succeeded(stored));
        _dataSets
            .Setup(p => p.Update(It.IsAny<IDataSetImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<IDataSetImplementationConfiguration, string, string, string, CancellationToken>((saved, _, _, _, _) => _saved = saved)
            .ReturnsAsync(Result.Succeeded());
        return new Route(_dataSets.Object, NoCategories(), Stores()).Patch(request);
    }

    private static CompoundDataSetConfiguration Compound(params DataSetSourceConfiguration[] sources) => new()
    {
        Id = DataSetId,
        Name = "Sales",
        Implementation = "Compound",
        Fields = [new DataSetFieldConfiguration { Name = "Id" }],
        Sources = [.. sources],
        SourceCombination = "Union",
    };

    private static FederatedDataSetConfiguration Federated(string? strategy, params DataSetSourceConfiguration[] sources) => new()
    {
        Id = DataSetId,
        Name = "Sales",
        Implementation = "Federated",
        Fields = [new DataSetFieldConfiguration { Name = "Id" }],
        Sources = [.. sources],
        SourceCombination = "Union",
        FederationStrategy = strategy,
    };

    private static DataSetSourceConfiguration Source(string name, string store) => new()
    {
        Name = name,
        SourceName = name,
        DataStoreName = store,
        SourceKind = "DataStore",
        Mappings = [new DataSetFieldMappingConfiguration { LogicalFieldName = "Id", PhysicalFieldName = "Id" }],
    };

    // A source the data set already has: what the request does not state, the stored source keeps.
    private static CreateDataSetSourceRequest Kept(string name, string store) => new() { SourceName = name, DataStoreName = store };

    // A source the data set does not have yet: it states what a stored one would keep, and maps the field a union reads from it.
    private static CreateDataSetSourceRequest Added(string name, string store) => new()
    {
        SourceName = name,
        DataStoreName = store,
        SourceKind = "DataStore",
        Priority = 2,
        SupportsPredicatePushdown = false,
        FieldMappings = [new DataSetFieldMappingPayload { DataSetFieldName = "Id", SourceFieldName = "Id", Ordinal = 0 }],
    };

    private static IDataStoreConfigurationProvider Stores()
    {
        var stores = new Mock<IDataStoreConfigurationProvider>(MockBehavior.Strict);
        foreach (var (name, id) in new[] { ("Sales", SalesId), ("Crm", CrmId) })
        {
            stores.Setup(s => s.Get(name, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(Mock.Of<IDataStoreImplementationConfiguration>(c => c.Id == id)));
        }

        return stores.Object;
    }

    private static ICategoryConfigurationProvider NoCategories()
    {
        var categories = new Mock<ICategoryConfigurationProvider>();
        categories
            .Setup(c => c.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DomainQuery query, CancellationToken _) => Result<ConfigurationPage<CategoryDomainConfiguration>>.Succeeded(new ConfigurationPage<CategoryDomainConfiguration>(query.Skip, query.Take, false, _ => NoRows())));
        return categories.Object;
    }

    private static async IAsyncEnumerable<CategoryDomainConfiguration> NoRows()
    {
        await Task.CompletedTask.ConfigureAwait(false);
        yield break;
    }
}

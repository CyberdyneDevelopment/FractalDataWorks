using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataContainers.Abstractions;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Logging;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Execution;
using Fdw.Services.Data.Transformations;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using IDataField = Fdw.Data.Abstractions.IDataField;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// What a Federated data set joins on and answers with (FDW-3629).
/// </summary>
/// <remarks>
/// Why these exist: the strategy used a source's field mappings only to translate the filter, then joined and returned the records in
/// the store's names. A join on a logical name read null on every record and matched nothing, with no error. Each source here is a
/// mocked record-capable connection whose records carry the store's column names.
/// </remarks>
public sealed class FederatedDataSetTypeTests
{
    private static readonly Guid OrdersConnection = Guid.Parse("11111111-0000-0000-0000-000000000001");
    private static readonly Guid CustomersConnection = Guid.Parse("11111111-0000-0000-0000-000000000002");
    private static readonly Guid RegionsConnection = Guid.Parse("11111111-0000-0000-0000-000000000003");

    internal sealed class Records(RecordSchema schema, IReadOnlyList<object?[]> rows) : IRecordSource<DataRecord>
    {
        public RecordSchema Schema => schema;

        public IEnumerable<Result<DataRecord>> Read() =>
            rows.Select(row => Result<DataRecord>.Succeeded(new DataRecord(schema, row)));

        public async IAsyncEnumerable<Result<DataRecord>> Read([EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            foreach (var row in rows)
            {
                await Task.Yield();
                cancellationToken.ThrowIfCancellationRequested();
                yield return Result<DataRecord>.Succeeded(new DataRecord(schema, row));
            }
        }

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    internal static RecordSchema Schema(params string[] names) =>
        new([.. names.Select(name => Mock.Of<IDataField>(field => field.Name == name))]);

    internal static DataSetSourceConfiguration Source(string name, string container, params (string Logical, string Physical)[] mappings) => new()
    {
        Name = name,
        SourceName = name,
        DataStoreName = "Store",
        PathValue = "dbo",
        ContainerName = container,
        Mappings = [.. mappings.Select(m => new DataSetFieldMappingConfiguration
        {
            Id = Guid.CreateVersion7(), Name = m.Logical, LogicalFieldName = m.Logical, PhysicalFieldName = m.Physical,
        })],
    };

    internal static DataSetExecutionContext Context(
        IReadOnlyList<DataSetSourceConfiguration> sources, DataSetJoinConfiguration join, IRecordSource<DataRecord> orders, Records customers, bool? joinsIgnoreCase = true)
        => Context(sources, orders, customers, "Join", [join], [], "Sequential", null, null, joinsIgnoreCase);

    // The policy a server's settings answer: whether a join in memory ignores case (FDW-8053).
    internal static IInMemoryJoinPolicy Joins(bool ignoresCase) => Answering(Result<bool>.Succeeded(ignoresCase));

    // The policy of a server whose setting cannot be read.
    internal static IInMemoryJoinPolicy UnreadableJoins() => Answering(Failure.From(DataGatewayLogger<FederatedDataSetTypeTests>.JoinPolicyMissing(NullLogger<FederatedDataSetTypeTests>.Instance, "CustomerOrders")));

    private static IInMemoryJoinPolicy Answering(Result<bool> answer) =>
        Mock.Of<IInMemoryJoinPolicy>(policy => policy.IgnoresCase(It.IsAny<CancellationToken>()) == Task.FromResult(answer));

    private static DataSetExecutionContext Context(
        IReadOnlyList<DataSetSourceConfiguration> sources,
        Records orders,
        Records customers,
        string? combination,
        IList<DataSetJoinConfiguration> joins,
        IList<DataSetFieldConfiguration> fields)
        => Context(sources, orders, customers, combination, joins, fields, "Sequential", null);

    private static DataSetExecutionContext Context(
        IReadOnlyList<DataSetSourceConfiguration> sources,
        IRecordSource<DataRecord> orders,
        Records customers,
        string? combination,
        IList<DataSetJoinConfiguration> joins,
        IList<DataSetFieldConfiguration> fields,
        string? strategy,
        FederationSettings? federation,
        Records? regions = null,
        bool? joinsIgnoreCase = true)
    {
        var stores = new Mock<IDataStoreProvider>();
        Store(stores, "Order", OrdersConnection);
        Store(stores, "Customer", CustomersConnection);

        var connections = new Mock<IDataConnectionProvider>();
        Connection(connections, OrdersConnection, orders);
        Connection(connections, CustomersConnection, customers);
        if (regions is not null)
        {
            Store(stores, "Region", RegionsConnection);
            Connection(connections, RegionsConnection, regions);
        }

        // Every mapping has no transformation attached: the resolver reads the attachments and finds none.
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.Execute<IEnumerable<FieldMappingTransformationConfiguration>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<FieldMappingTransformationConfiguration>>.Succeeded([]));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        var resolver = new FieldMappingTransformationResolver(
            gateways.Object,
            new TransformationConfigurationProvider(
                NullLogger<TransformationConfigurationProvider>.Instance, gateways.Object, "PlatformConfiguration", "transform", "Transformation",
                TransformationDescriptionDoubles.Writer(), TransformationDescriptionDoubles.Queries(), Mock.Of<Fdw.Services.Configuration.IRunContentSaveGate>(gate => gate.Admits(It.IsAny<Fdw.Services.Configuration.RunContentChange>(), It.IsAny<System.Threading.CancellationToken>()) == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded()))));

        var config = new FederatedDataSetConfiguration
        {
            Name = "CustomerOrders",
            Implementation = "Federated",
            FederationStrategy = strategy,
            Fields = fields,
            Sources = [.. sources],
            SourceCombination = combination,
            Joins = joins,
        };

        return new DataSetExecutionContext(
            config,
            connections.Object,
            stores.Object,
            new PredicatePushdownAnalyzer(NullLogger<PredicatePushdownAnalyzer>.Instance),
            resolver,
            NullLogger.Instance, new ContainerReader(null, null, null),
            federation: federation, joinPolicy: joinsIgnoreCase is { } ignores ? Joins(ignores) : UnreadableJoins());
    }

    private static void Store(Mock<IDataStoreProvider> stores, string container, Guid connectionId)
    {
        var found = new Mock<IDataContainer> { DefaultValue = DefaultValue.Mock };
        found.Setup(c => c.Parent.Store.ConnectionId).Returns(connectionId);
        stores.Setup(s => s.Get("Store", "dbo", container, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataContainer>.Succeeded(found.Object));
    }

    private static void Connection(Mock<IDataConnectionProvider> connections, Guid id, IRecordSource<DataRecord> records)
    {
        var connection = new Mock<IDataConnection>();
        connection.As<IRecordSourceConnection>()
            .Setup(c => c.OpenRecordSource(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IRecordSource<DataRecord>>.Succeeded(records));
        connections.Setup(c => c.Get(id, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataConnection>.Succeeded(connection.Object));
    }

    private static DataSetJoinConfiguration Join(string type, string left = "CustomerId", string right = "CustomerId") => new()
    {
        LeftSourceName = "Orders", RightSourceName = "Customers", JoinType = type, Ordinal = 1,
        // A Cross join states no column pair (FDW-6808).
        Columns = string.Equals(type, "Cross", StringComparison.OrdinalIgnoreCase) ? [] : [new DataSetJoinColumnConfiguration { LeftFieldName = left, RightFieldName = right }],
    };

    private static IReadOnlyList<DataSetSourceConfiguration> MappedSources() =>
    [
        Source("Orders", "Order", ("CustomerId", "cust_id"), ("OrderTotal", "total")),
        Source("Customers", "Customer", ("CustomerId", "id"), ("CustomerName", "name")),
    ];

    private static Records Orders() => new(Schema("cust_id", "total"), [[7, 10m], [8, 25m]]);

    private static Records Customers() => new(Schema("id", "name"), [[7, "Acme"]]);

    internal static Task<Result<IEnumerable<DataRecord>>> Run(DataSetExecutionContext context) =>
        new FederatedDataSetType().Execute<IEnumerable<DataRecord>>(context, new QueryCommand<DataRecord>(), TestContext.Current.CancellationToken);

    // Two sources that each map both fields of the data set, under their own column names, for a union (FDW-6946).
    private static IReadOnlyList<DataSetSourceConfiguration> UnionSources() =>
    [
        Source("Orders", "Order", ("CustomerId", "cust_id"), ("Name", "label")),
        Source("Customers", "Customer", ("CustomerId", "id"), ("Name", "name")),
    ];

    private static List<DataSetFieldConfiguration> UnionFields() =>
        [new DataSetFieldConfiguration { Name = "Name", Ordinal = 0 }, new DataSetFieldConfiguration { Name = "CustomerId", Ordinal = 1 }];

    [Fact]
    [Trait("Category", "DataSets.FDW6946")]
    public async Task AUnionStacksEverySourcesRowsInTheDataSetsFieldOrder()
    {
        var result = await Run(Context(
            UnionSources(), new Records(Schema("cust_id", "label"), [[7, "first"], [8, "second"]]), Customers(), "Union", [], UnionFields()));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        var rows = resultValue.ShouldNotBeNull().ToList();
        rows.Count.ShouldBe(3, "every row of every source is kept");
        rows.ShouldAllBe(row => string.Equals(row.Schema.GetFieldName(0), "Name", StringComparison.Ordinal) && string.Equals(row.Schema.GetFieldName(1), "CustomerId", StringComparison.Ordinal));
        rows.Select(row => row["Name"]).ShouldBe(["first", "second", "Acme"]);
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6946")]
    public async Task SeveralSourcesThatStateNeitherAJoinNorAUnionAreRefusedNotStacked()
    {
        var result = await Run(Context(UnionSources(), Orders(), Customers(), null, [], UnionFields()));

        result.HasSucceeded(out _).ShouldBeFalse();
        result.Code!.Code.ShouldBe("DATASETS-20033");
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6946")]
    public async Task AUnionSourceWhoseRowsDoNotCarryAFieldIsRefusedNamingIt()
    {
        var unmapped = new[] { Source("Orders", "Order", ("CustomerId", "cust_id"), ("Name", "label")), Source("Customers", "Customer", ("CustomerId", "id"), ("Name", "missing")) };

        var result = await Run(Context(unmapped, new Records(Schema("cust_id", "label"), [[7, "first"]]), Customers(), "Union", [], UnionFields()));

        result.HasSucceeded(out _).ShouldBeFalse();
        result.Code!.Code.ShouldBe("DATASETS-20036");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Customers");
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6806")]
    public async Task ADataSetThatStatesNoStrategyReadsUnderTheConfiguredDefault()
    {
        var result = await Run(Context(MappedSources(), Orders(), Customers(), "Join", [Join("Inner")], [], null, Settings("Parallel", new FederationStrategySettings(null, 2, null))));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue.ShouldNotBeNull().ShouldHaveSingleItem()["CustomerName"].ShouldBe("Acme");
    }

    private static FederationSettings Settings(string strategy, FederationStrategySettings options) =>
        new(strategy, new Dictionary<string, FederationStrategySettings>(StringComparer.OrdinalIgnoreCase) { [strategy] = options });

    [Fact]
    [Trait("Category", "DataSets.FDW6901")]
    public async Task TheFdwLevelSettingWinsOverTheStrategysDeclaredValue()
    {
        // Sequential declares reading in turn; the FDW-level setting makes it read in parallel, two at once, and the rows are the same.
        var result = await Run(Context(MappedSources(), Orders(), Customers(), "Join", [Join("Inner")], [], "Sequential", Settings("Sequential", new FederationStrategySettings(true, 2, true))));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue.ShouldNotBeNull().ShouldHaveSingleItem()["CustomerName"].ShouldBe("Acme");
    }

    [Fact]
    [Trait("Category", "DataSets.FDW6806")]
    public async Task ADataSetThatStatesNoStrategyWithNoSettingsRegisteredIsRefused()
    {
        var result = await Run(Context(MappedSources(), Orders(), Customers(), "Join", [Join("Inner")], [], null, null));

        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("no FederationSettings");
    }

    [Fact]
    [Trait("Category", "DataSets.FDW3629")]
    public async Task SourcesWithDifferentPhysicalNamesJoinOnTheirLogicalNamesAndAnswerInThem()
    {
        var result = await Run(Context(MappedSources(), Join("Inner"), Orders(), Customers()));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        var row = resultValue.ShouldNotBeNull().ShouldHaveSingleItem();
        row["CustomerName"].ShouldBe("Acme");
        row["OrderTotal"].ShouldBe(10m);
        row.Schema.GetFieldOrdinal("cust_id").ShouldBe(-1, "the result speaks the data set's names, not the store's");
    }

    [Fact]
    [Trait("Category", "DataSets.FDW3629")]
    public async Task ALeftJoinKeepsTheLeftRowsThatMatchNothing()
    {
        var result = await Run(Context(MappedSources(), Join("Left"), Orders(), Customers()));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        var rows = resultValue.ShouldNotBeNull().ToList();
        rows.Count.ShouldBe(2);
        rows.Single(r => Equals(r["OrderTotal"], 25m))["CustomerName"].ShouldBeNull();
    }

    [Fact]
    [Trait("Category", "DataSets.FDW3629")]
    public async Task AKeyBothSidesNameTheSameIsKeptOnceSoALeftRowThatMatchesNothingKeepsItsKey()
    {
        var result = await Run(Context(MappedSources(), Join("Left"), Orders(), Customers()));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        var unmatched = resultValue.ShouldNotBeNull().Single(r => Equals(r["OrderTotal"], 25m));
        unmatched["CustomerId"].ShouldBe(8, "the right side's null must not shadow the left row's own key");
        unmatched.Schema.Fields.Count(f => string.Equals(f.Name, "CustomerId", StringComparison.OrdinalIgnoreCase)).ShouldBe(1);
    }

    [Fact]
    [Trait("Category", "DataSets.FDW3629")]
    public async Task AJoinOnAFieldItsSourceDoesNotHaveIsRefusedNotAnsweredWithNothing()
    {
        var result = await Run(Context(MappedSources(), Join("Inner", left: "Region"), Orders(), Customers()));

        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Region");
    }

    [Fact]
    [Trait("Category", "DataSets.FDW3629")]
    public async Task SourcesWithNoMappingsJoinOnTheirOwnNames()
    {
        var result = await Run(Context(
            [Source("Orders", "Order"), Source("Customers", "Customer")],
            Join("Inner", left: "cust_id", right: "id"),
            Orders(),
            Customers()));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue.ShouldNotBeNull().ShouldHaveSingleItem()["name"].ShouldBe("Acme");
    }

    // FDW-5049: the whole read filter applies to the joined rows. These sources answer every row whatever they are asked, so what the
    // result keeps is what the data set filtered after the join.
    private static Task<Result<IEnumerable<DataRecord>>> RunFiltered(DataSetExecutionContext context, IFilterNode root) =>
        new FederatedDataSetType().Execute<IEnumerable<DataRecord>>(
            context, new QueryCommand<DataRecord> { Filter = new FilterExpression { Root = root } }, TestContext.Current.CancellationToken);

    private static FilterCondition Where(string field, string op, object? value) =>
        new() { PropertyName = field, Operator = FilterOperators.ByName(op), Value = value };

    [Fact]
    [Trait("Category", "DataSets.FDW5049")]
    public async Task AConditionOnASourceThatDoesNotFilterIsAppliedToTheJoinedRows()
    {
        var result = await RunFiltered(Context(MappedSources(), Join("Left"), Orders(), Customers()), Where("OrderTotal", "GreaterThan", 15m));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue.ShouldNotBeNull().ShouldHaveSingleItem()["OrderTotal"].ShouldBe(25m);
    }

    [Fact]
    [Trait("Category", "DataSets.FDW5049")]
    public async Task AConditionOnAFieldBothSourcesMapIsAppliedToTheJoinedRowNotToTheFirstSourceOnly()
    {
        var result = await RunFiltered(Context(MappedSources(), Join("Left"), Orders(), Customers()), Where("CustomerId", "Equal", 8));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        var row = resultValue.ShouldNotBeNull().ShouldHaveSingleItem();
        row["OrderTotal"].ShouldBe(25m);
        row["CustomerName"].ShouldBeNull();
    }

    [Fact]
    [Trait("Category", "DataSets.FDW5049")]
    public async Task AConditionOnTheOptionalSideOfALeftJoinIsAppliedToTheJoinedRows()
    {
        var result = await RunFiltered(Context(MappedSources(), Join("Left"), Orders(), Customers()), Where("CustomerName", "IsNull", null));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue.ShouldNotBeNull().ShouldHaveSingleItem()["OrderTotal"].ShouldBe(25m);
    }

    [Fact]
    [Trait("Category", "DataSets.FDW5049")]
    public async Task AConditionOnAFieldTheJoinedRowsDoNotCarryIsRefused()
    {
        var result = await RunFiltered(Context(MappedSources(), Join("Inner"), Orders(), Customers()), Where("Region", "Equal", "north"));

        result.IsFailure.ShouldBeTrue();
        result.FirstFailureMessage().ShouldNotBeNull().Code.ShouldBe("DATA-21202");
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Region");
    }

    [Fact]
    [Trait("Category", "DataSets.FDW5049")]
    public async Task AJoinToASourceOutsideTheDataSetIsRefusedBeforeAnySourceIsRead()
    {
        var join = Join("Inner");
        join.RightSourceName = "Suppliers";

        var result = await Run(Context(MappedSources(), join, Orders(), Customers()));

        result.IsFailure.ShouldBeTrue();
        result.Code!.Code.ShouldBe("DATASETS-20021");
    }

    [Fact]
    [Trait("Category", "DataSets.FDW5049")]
    public void OnlyAConditionOneFilteringSourceHoldsOutsideAnOuterJoinsOptionalSideIsPushedDown()
    {
        var sources = new List<DataSetSourceConfiguration>
        {
            Source("Orders", "Order", ("CustomerId", "cust_id"), ("OrderTotal", "total")),
            Source("Customers", "Customer", ("CustomerId", "id"), ("CustomerName", "name")),
        };
        sources.ForEach(source => source.SupportsPredicatePushdown = true);
        var dataSet = new FederatedDataSetConfiguration { Name = "CustomerOrders", Implementation = "Federated", Sources = sources, SourceCombination = "Join", Joins = [Join("Left")] };
        var mappings = sources.ToDictionary(s => s.SourceName, s => s.FieldMappings, StringComparer.OrdinalIgnoreCase);
        var filter = new FilterExpression
        {
            Root = new FilterGroup
            {
                Operator = LogicalOperator.And,
                Nodes = [Where("OrderTotal", "GreaterThan", 15m), Where("CustomerId", "Equal", 8), Where("CustomerName", "Equal", "Acme")],
            },
        };

        var decomposed = new PredicatePushdownAnalyzer(NullLogger<PredicatePushdownAnalyzer>.Instance)
            .DecomposeBySource(filter, dataSet, sources, mappings);

        decomposed.HasSucceeded(out var decomposedValue).ShouldBeTrue(decomposed.CurrentMessage);
        // OrderTotal is the Orders source's alone; CustomerId is held by both; CustomerName is on the left join's optional side.
        var pushed = decomposedValue.ShouldNotBeNull().ShouldHaveSingleItem();
        pushed.Key.ShouldBe("Orders");
        pushed.Value.Root.ShouldBeAssignableTo<IFilterCondition>().ShouldNotBeNull().PropertyName.ShouldBe("total");
    }

    // Two customers, one with no order: the right side's row that matches nothing (FDW-5087).
    private static Records TwoCustomers() => new(Schema("id", "name"), [[7, "Acme"], [9, "Zenith"]]);

    [Fact]
    [Trait("Category", "DataSets.FDW5087")]
    public async Task ARightJoinKeepsTheRightRowsThatMatchNothingWithTheirOwnKey()
    {
        var result = await Run(Context(MappedSources(), Join("Right"), Orders(), TwoCustomers()));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        var rows = resultValue.ShouldNotBeNull().ToList();
        rows.Count.ShouldBe(2, "the matched pair and the customer with no order; the order with no customer is dropped");
        var unmatched = rows.Single(r => Equals(r["CustomerName"], "Zenith"));
        unmatched["CustomerId"].ShouldBe(9, "the right row's key fills the shared key's place");
        unmatched["OrderTotal"].ShouldBeNull();
        rows.ShouldNotContain(r => Equals(r["OrderTotal"], 25m));
    }

    [Fact]
    [Trait("Category", "DataSets.FDW5087")]
    public async Task AFullJoinKeepsTheRowsOfBothSidesThatMatchNothing()
    {
        var result = await Run(Context(MappedSources(), Join("Full"), Orders(), TwoCustomers()));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        var rows = resultValue.ShouldNotBeNull().ToList();
        rows.Select(r => (r["CustomerId"], r["OrderTotal"], r["CustomerName"])).ShouldBe(
            new (object?, object?, object?)[] { (7, 10m, "Acme"), (8, 25m, null), (9, null, "Zenith") }, ignoreOrder: true);
    }

    [Fact]
    [Trait("Category", "DataSets.FDW5087")]
    public async Task ACrossJoinPairsEveryLeftRowWithEveryRightRow()
    {
        var result = await Run(Context(MappedSources(), Join("Cross"), Orders(), TwoCustomers()));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue.ShouldNotBeNull().Select(r => (r["OrderTotal"], r["CustomerName"])).ShouldBe(
            new (object?, object?)[] { (10m, "Acme"), (10m, "Zenith"), (25m, "Acme"), (25m, "Zenith") }, ignoreOrder: true);
    }

    [Theory]
    [Trait("Category", "DataSets.FDW5087")]
    [Trait("Category", "DataSets.FDW5099")]
    [InlineData("None", "DATASETS-20028")]
    [InlineData("Outer", "DATASETS-20029")]
    [InlineData("", "DATASETS-20030")]
    public async Task AJoinTypeThatDoesNotJoinIsRefusedWithItsOwnCodeNotRunAsInner(string joinType, string code)
    {
        var result = await Run(Context(MappedSources(), Join(joinType), Orders(), TwoCustomers()));

        result.IsFailure.ShouldBeTrue();
        result.Code!.Code.ShouldBe(code);
        result.CurrentMessage.ShouldNotBeNull().ShouldContain(joinType);
    }

    [Theory]
    [Trait("Category", "DataSets.FDW5099")]
    [InlineData("left")]
    [InlineData("LEFT")]
    public async Task AJoinTypeIsTheSameOptionWhateverItsCase(string joinType)
    {
        var result = await Run(Context(MappedSources(), Join(joinType), Orders(), Customers()));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        resultValue.ShouldNotBeNull().Count().ShouldBe(2, "a left join keeps the order with no customer");
    }

    // FDW-6810: a join of several column pairs. Order 25 differs from customer 7 only by region, order 40 states no region, order 55 differs
    // from customer 8 only by year; customer 9 states no region and has no order.
    private static IReadOnlyList<DataSetSourceConfiguration> KeyedSources() =>
    [
        Source("Orders", "Order", ("CustomerId", "cust_id"), ("OrderTotal", "total"), ("Region", "order_region"), ("Year", "order_year")),
        Source("Customers", "Customer", ("CustomerId", "id"), ("CustomerName", "name"), ("Region", "region"), ("Year", "year")),
    ];

    private static Records KeyedOrders() => new(
        Schema("cust_id", "total", "order_region", "order_year"),
        [[7, 10m, "north", 2020], [7, 25m, "south", 2020], [7, 40m, null, 2020], [8, 55m, "east", 2021]]);

    private static Records KeyedCustomers() => new(
        Schema("id", "name", "region", "year"),
        [[7, "Acme", "north", 2020], [8, "Bolt", "east", 2020], [9, "Zenith", null, 2020]]);

    private static DataSetJoinConfiguration Keyed(string type, params (string Left, string Right)[] pairs) => new()
    {
        LeftSourceName = "Orders", RightSourceName = "Customers", JoinType = type, Ordinal = 1,
        Columns = [.. pairs.Select((pair, ordinal) => new DataSetJoinColumnConfiguration { LeftFieldName = pair.Left, RightFieldName = pair.Right, Ordinal = ordinal })],
    };

    private static DataSetJoinConfiguration KeyedBy(string type, int pairs) =>
        Keyed(type, [.. new[] { ("CustomerId", "CustomerId"), ("Region", "Region"), ("Year", "Year") }.Take(pairs)]);

    // Each row as total:customer, in a stated order.
    private static string Pairings(IEnumerable<DataRecord> rows) =>
        string.Join(";", rows.Select(row => string.Create(CultureInfo.InvariantCulture, $"{row["OrderTotal"]}:{row["CustomerName"]}")).Order(StringComparer.Ordinal));

    [Theory]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets.FDW6810")]
    [InlineData("Inner", 1, "10:Acme;25:Acme;40:Acme;55:Bolt")]
    [InlineData("Inner", 2, "10:Acme;55:Bolt")]
    [InlineData("Inner", 3, "10:Acme")]
    [InlineData("Left", 2, "10:Acme;25:;40:;55:Bolt")]
    [InlineData("Left", 3, "10:Acme;25:;40:;55:")]
    [InlineData("Right", 2, "10:Acme;55:Bolt;:Zenith")]
    [InlineData("Right", 3, "10:Acme;:Bolt;:Zenith")]
    [InlineData("Full", 2, "10:Acme;25:;40:;55:Bolt;:Zenith")]
    [InlineData("Full", 3, "10:Acme;25:;40:;55:;:Bolt;:Zenith")]
    public async Task ARowMatchesOnlyWhenEveryPairIsEqualAndTheTypeKeepsItsUnmatchedRows(string joinType, int pairs, string expected)
    {
        var result = await Run(Context(KeyedSources(), KeyedBy(joinType, pairs), KeyedOrders(), KeyedCustomers()));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        Pairings(resultValue.ShouldNotBeNull()).ShouldBe(string.Join(";", expected.Split(';').Order(StringComparer.Ordinal)));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets.FDW6810")]
    public async Task AnUnmatchedRightRowFillsEverySharedKeyWithItsOwnValue()
    {
        var result = await Run(Context(KeyedSources(), KeyedBy("Right", 3), KeyedOrders(), KeyedCustomers()));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        var unmatched = resultValue.ShouldNotBeNull().Single(row => Equals(row["CustomerName"], "Bolt"));
        (unmatched["CustomerId"], unmatched["Region"], unmatched["Year"], unmatched["OrderTotal"]).ShouldBe(((object?)8, (object?)"east", (object?)2020, (object?)null));
        foreach (var shared in new[] { "CustomerId", "Region", "Year" })
            unmatched.Schema.Fields.Count(f => string.Equals(f.Name, shared, StringComparison.OrdinalIgnoreCase)).ShouldBe(1, shared);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets.FDW6810")]
    public async Task APairWhoseColumnsAreCalledDifferentlyKeepsBothAndLeavesTheLeftOneEmptyOnAnUnmatchedRightRow()
    {
        IReadOnlyList<DataSetSourceConfiguration> sources =
        [
            KeyedSources()[0],
            Source("Customers", "Customer", ("CustomerId", "id"), ("CustomerName", "name"), ("HomeRegion", "region"), ("Year", "year")),
        ];

        var join = Keyed("Right", ("CustomerId", "CustomerId"), ("Region", "HomeRegion"), ("Year", "Year"));

        var result = await Run(Context(sources, join, KeyedOrders(), KeyedCustomers()));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        var bolt = resultValue.ShouldNotBeNull().Single(row => Equals(row["CustomerName"], "Bolt"));
        (bolt["CustomerId"], bolt["Region"], bolt["HomeRegion"]).ShouldBe(((object?)8, (object?)null, (object?)"east"));
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets.FDW6810")]
    public async Task AChainedJoinMatchesTheRowsSoFarOnEveryPairOfItsOwn()
    {
        var sources = new List<DataSetSourceConfiguration>(KeyedSources())
        {
            Source("Regions", "Region", ("Region", "code"), ("CustomerName", "customer"), ("Manager", "manager")),
        };
        var regions = new Records(Schema("code", "customer", "manager"), [["north", "Acme", "Ann"], ["east", "Acme", "Ed"], ["east", "Bolt", "Eve"]]);
        var second = new DataSetJoinConfiguration
        {
            LeftSourceName = "Customers", RightSourceName = "Regions", JoinType = "Left", Ordinal = 2,
            Columns =
            [
                new DataSetJoinColumnConfiguration { LeftFieldName = "Region", RightFieldName = "Region", Ordinal = 0 },
                new DataSetJoinColumnConfiguration { LeftFieldName = "CustomerName", RightFieldName = "CustomerName", Ordinal = 1 },
            ],
        };

        var result = await Run(Context(sources, KeyedOrders(), KeyedCustomers(), "Join", [KeyedBy("Inner", 2), second], [], "Sequential", null, regions));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        // East has two managers: the customer, the second pair, decides which one order 55 reads.
        resultValue.ShouldNotBeNull().Select(r => (r["OrderTotal"], r["Manager"])).ShouldBe(
            new (object?, object?)[] { (10m, "Ann"), (55m, "Eve") }, ignoreOrder: true);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets.FDW6810")]
    public async Task AFilterBesideAJoinOfSeveralPairsCutsTheJoinedRows()
    {
        var result = await RunFiltered(Context(KeyedSources(), KeyedBy("Left", 2), KeyedOrders(), KeyedCustomers()), Where("OrderTotal", "GreaterThan", 15m));

        result.HasSucceeded(out var resultValue).ShouldBeTrue(result.CurrentMessage);
        Pairings(resultValue.ShouldNotBeNull()).ShouldBe("25:;40:;55:Bolt");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets.FDW6810")]
    public async Task ASecondPairOnAFieldItsSourceDoesNotHaveIsRefused()
    {
        var result = await Run(Context(KeyedSources(), Keyed("Inner", ("CustomerId", "CustomerId"), ("Region", "Warehouse")), KeyedOrders(), KeyedCustomers()));

        result.HasSucceeded(out _).ShouldBeFalse();
        result.CurrentMessage.ShouldNotBeNull().ShouldContain("Warehouse");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets.FDW6810")]
    public async Task ACrossJoinThatStatesPairsIsRefused()
    {
        var result = await Run(Context(KeyedSources(), KeyedBy("Cross", 2), KeyedOrders(), KeyedCustomers()));

        result.IsFailure.ShouldBeTrue();
        result.Code!.Code.ShouldBe("DATASETS-20044");
    }
}

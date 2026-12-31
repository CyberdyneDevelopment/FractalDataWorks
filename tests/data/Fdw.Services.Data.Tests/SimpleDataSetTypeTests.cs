using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataContainers.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Execution;
using Fdw.Services.Data.Transformations;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// What a read through a Simple data set hands to its source.
/// </summary>
/// <remarks>
/// Why these exist (FDW-877): the strategy took the caller's filter, ordering and paging with
/// <c>command is QueryCommand&lt;T&gt;</c>, where T is the RESULT type. A caller asking for
/// <c>IEnumerable&lt;IDataRow&gt;</c> with a <c>QueryCommand&lt;IDataRow&gt;</c> never matched, so every
/// data set read ran unfiltered and unpaged, and nothing tested it. The source here is a mocked
/// connection that records the command it receives.
/// </remarks>
public sealed class SimpleDataSetTypeTests
{
    private static readonly Guid ConnectionId = Guid.Parse("11111111-2222-3333-4444-555555555555");

    // The data set's fields: a key field a page follows, and one that is not (FDW-3454).
    private static DataSetFieldConfiguration[] KeyedFields() =>
    [
        new DataSetFieldConfiguration { Name = "Id", Ordinal = 0, IsKey = true },
        new DataSetFieldConfiguration { Name = "Name", Ordinal = 1 },
        new DataSetFieldConfiguration { Name = "Abbreviation", Ordinal = 2, IsKey = true },
    ];

    private static (DataSetExecutionContext Context, Func<IDataCommand?> Received) BuildContext(params DataSetFieldConfiguration[] fields)
        => BuildContextOver([], fields);

    private static (DataSetExecutionContext Context, Func<IDataCommand?> Received) BuildContextOver(IReadOnlyList<IDataRow> rows, DataSetFieldConfiguration[] fields)
    {
        var container = new Mock<IDataContainer> { DefaultValue = DefaultValue.Mock };
        container.Setup(c => c.Parent.Store.ConnectionId).Returns(ConnectionId);

        var stores = new Mock<IDataStoreProvider>();
        stores.Setup(s => s.Get("Store", "dbo", "Team", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataContainer>.Succeeded(container.Object));

        IDataCommand? received = null;
        var connection = new Mock<IDataConnection>();
        connection.Setup(c => c.Execute<IEnumerable<IDataRow>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, IDataContainer, CancellationToken>((command, _, _) => received = command)
            .ReturnsAsync(Result<IEnumerable<IDataRow>>.Succeeded(rows));

        var connections = new Mock<IDataConnectionProvider>();
        connections.Setup(c => c.Get(ConnectionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataConnection>.Succeeded(connection.Object));

        // The source has no field mappings, so the resolver returns before it reads anything; its
        // collaborators are never called.
        var gateways = new Mock<IConfigurationGatewayProvider>();
        var resolver = new FieldMappingTransformationResolver(
            gateways.Object,
            new TransformationConfigurationProvider(
                NullLogger<TransformationConfigurationProvider>.Instance, gateways.Object, "PlatformConfiguration", "transform", "Transformation",
                TransformationDescriptionDoubles.Writer(), TransformationDescriptionDoubles.Queries(), Mock.Of<Fdw.Services.Configuration.IRunContentSaveGate>(gate => gate.Admits(It.IsAny<Fdw.Services.Configuration.RunContentChange>(), It.IsAny<System.Threading.CancellationToken>()) == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded()))));

        var config = new SimpleDataSetConfiguration
        {
            Name = "Teams",
            Implementation = "Simple",
            Fields = fields,
            Sources =
            [
                new DataSetSourceConfiguration
                {
                    Name = "TeamsSource",
                    SourceName = "TeamsSource",
                    DataStoreName = "Store",
                    PathValue = "dbo",
                    ContainerName = "Team",
                    SupportsPredicatePushdown = true,
                },
            ],
        };

        return (
            new DataSetExecutionContext(
                config,
                connections.Object,
                stores.Object,
                new PredicatePushdownAnalyzer(NullLogger<PredicatePushdownAnalyzer>.Instance),
                resolver,
                NullLogger.Instance, new ContainerReader(null, null, null)),
            () => received);
    }

    [Fact]
    [Trait("Category", "DataSets.FDW877")]
    public async Task ReadAsRowsCarriesTheCallersFilterAndPagingToTheSource()
    {
        var (context, received) = BuildContext(KeyedFields());
        var query = new QueryCommand<IDataRow>
        {
            Filter = new FilterExpression
            {
                Root = new FilterCondition
                {
                    PropertyName = "Conference",
                    Operator = FilterOperators.ByName("Equal"),
                    Value = "AFC",
                },
            },
            Paging = new PagingExpression { Skip = 0, Take = 4 },
        };

        var result = await new SimpleDataSetType()
            .Execute<IEnumerable<IDataRow>>(context, query, TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeTrue(result.CurrentMessage);
        var sent = received().ShouldBeAssignableTo<IQueryCommand>();
        sent.ShouldNotBeNull();
        sent.Filter.ShouldNotBeNull("the caller's filter must reach the source");
        sent.Paging.ShouldNotBeNull("the caller's paging must reach the source");
        sent.Paging.Take.ShouldBe(4);
    }

    [Fact]
    [Trait("Category", "DataSets.FDW3454")]
    public async Task APageWithNoStatedOrderingFollowsTheDataSetsKeyFieldsInTheirDeclaredOrder()
    {
        var (context, received) = BuildContext(KeyedFields());

        var result = await new SimpleDataSetType().Execute<IEnumerable<IDataRow>>(
            context, new QueryCommand<IDataRow> { Paging = new PagingExpression { Skip = 0, Take = 4 } }, TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeTrue(result.CurrentMessage);
        var sent = received().ShouldBeAssignableTo<IQueryCommand>();
        sent.ShouldNotBeNull();
        var ordered = sent.Ordering.ShouldNotBeNull().OrderedFields;
        // The key fields in their declared order, never the source's first column.
        ordered.Select(field => field.PropertyName).ToList().ShouldBe(new[] { "Id", "Abbreviation" });
        ordered.ShouldAllBe(field => field.Direction.IsAscending);
    }

    [Fact]
    [Trait("Category", "DataSets.FDW5024")]
    public async Task APageWithAStatedOrderingKeepsItAndEndsOnTheKeyFields()
    {
        var (context, received) = BuildContext(KeyedFields());
        var stated = new OrderingExpression { OrderedFields = [new OrderedField { PropertyName = "Name", Direction = SortDirections.Descending }] };

        var result = await new SimpleDataSetType().Execute<IEnumerable<IDataRow>>(
            context, new QueryCommand<IDataRow> { Ordering = stated, Paging = new PagingExpression { Skip = 0, Take = 4 } }, TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeTrue(result.CurrentMessage);
        var sent = received().ShouldBeAssignableTo<IQueryCommand>();
        sent.ShouldNotBeNull();
        // FDW-5024: the stated order first, then the keys it leaves out, so rows sharing a Name still have one place across pages.
        sent.Ordering.ShouldNotBeNull().OrderedFields.Select(field => field.PropertyName).ToList().ShouldBe(new[] { "Name", "Id", "Abbreviation" });
    }

    [Fact]
    [Trait("Category", "DataSets.FDW3454")]
    public async Task APageOfADataSetThatDeclaresNoKeyFieldIsRefusedNamingItAndNeverReachesTheSource()
    {
        var (context, received) = BuildContext(new DataSetFieldConfiguration { Name = "Name", Ordinal = 0 });

        var result = await new SimpleDataSetType().Execute<IEnumerable<IDataRow>>(
            context, new QueryCommand<IDataRow> { Paging = new PagingExpression { Skip = 0, Take = 4 } }, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages[^1].Code.ShouldEndWith("-20004");
        var message = result.CurrentMessage.ShouldNotBeNull();
        message.ShouldContain("Teams");
        message.ShouldContain("key fields");
        received().ShouldBeNull("a refused read is not sent to the source");
    }

    [Fact]
    [Trait("Category", "DataSets.FDW877")]
    public async Task ReadWithNoFilterSendsNoFilter()
    {
        var (context, received) = BuildContext();

        var result = await new SimpleDataSetType()
            .Execute<IEnumerable<IDataRow>>(context, new QueryCommand<IDataRow>(), TestContext.Current.CancellationToken);

        result.HasSucceeded(out _).ShouldBeTrue(result.CurrentMessage);
        var sent = received().ShouldBeAssignableTo<IQueryCommand>();
        sent.ShouldNotBeNull();
        sent.Filter.ShouldBeNull();
        sent.Paging.ShouldBeNull();
    }

    // FDW-10760: a row without its calculated value looks like a row whose value is empty, so the read fails.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataSets")]
    public async Task ACalculatedFieldThatThrowsFailsTheReadWithTheFieldAndTheReason()
    {
        var (context, _) = BuildContextOver(
            DataSetExecutionHelpers.DictionariesToRows([new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["Name"] = "Bears" }]),
            [
                new DataSetFieldConfiguration { Name = "Name", Ordinal = 0 },
                new DataSetFieldConfiguration { Name = "Wins", Ordinal = 1, Calculator = _ => throw new InvalidOperationException("no games were played") },
            ]);

        var result = await new SimpleDataSetType()
            .Execute<IEnumerable<IDataRow>>(context, new QueryCommand<IDataRow>(), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.FailureReason().Code.ShouldBe("DATAGATEWAY-91003");
        result.FailureReason().Message.ShouldBe("Failed to calculate field Wins in dataset Teams: no games were played");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "DataSets")]
    public async Task ACalculatedFieldIsAnsweredWithItsValue()
    {
        var (context, _) = BuildContextOver(
            DataSetExecutionHelpers.DictionariesToRows([new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["Name"] = "Bears" }]),
            [
                new DataSetFieldConfiguration { Name = "Name", Ordinal = 0 },
                new DataSetFieldConfiguration { Name = "Wins", Ordinal = 1, Calculator = _ => 11 },
            ]);

        var result = await new SimpleDataSetType()
            .Execute<IEnumerable<IDataRow>>(context, new QueryCommand<IDataRow>(), TestContext.Current.CancellationToken);

        result.ShouldHaveSucceeded().ShouldHaveSingleItem().AsDictionary()["Wins"].ShouldBe(11);
    }
}

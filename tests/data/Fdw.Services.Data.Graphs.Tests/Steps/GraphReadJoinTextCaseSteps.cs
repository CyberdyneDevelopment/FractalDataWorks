using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Graphs.Tests.Steps;

/// <summary>The steps of GraphReadJoinTextCase.feature: a read of a Graph data set whose merge join matches text keys by the server's choice.</summary>
[Binding]
internal sealed class GraphReadJoinTextCaseSteps
{
    private readonly GraphReadJoinTextCaseScenario _scenario;

    public GraphReadJoinTextCaseSteps(GraphReadJoinTextCaseScenario scenario) => _scenario = scenario;

    [Given("orders keyed {string} and {string}")]
    public void GivenOrdersKeyed(string first, string second) => _scenario.Orders = [first, second];

    [Given("refunds keyed {string} and {string}")]
    public void GivenRefundsKeyed(string first, string second) => _scenario.Refunds = [first, second];

    [Given("the server's joins in memory ignore case")]
    public void GivenJoinsIgnoreCase() => _scenario.Policy = JoinChoices.Answering(GenericResult<bool>.Success(true));

    [Given("the server's joins in memory match exact text")]
    public void GivenJoinsMatchExactText() => _scenario.Policy = JoinChoices.Answering(GenericResult<bool>.Success(false));

    [Given("the server's choice about case in joins cannot be read because {string}")]
    public void GivenTheChoiceCannotBeRead(string reason) =>
        _scenario.Policy = JoinChoices.Answering(GenericResult<bool>.Failure(new GenericMessage(reason)));

    [When("the Graph data set that joins orders to refunds is read")]
    public async Task WhenTheGraphDataSetIsRead() =>
        _scenario.Read = await new GraphDataSetRunner(
                new GraphDataSetReadOptions(100, 10, 2),
                new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
                NullLogger<GraphDataSetRunner>.Instance,
                new FederationSettings("Sequential", new Dictionary<string, FederationStrategySettings>()),
                _scenario.Policy)
            .Read(Gateway(), Joined(), TestContext.Current.CancellationToken);

    [Then("the read answers the orders {string} and {string}")]
    public void ThenTheReadAnswersTheOrders(string first, string second) => AnsweredKeys().ShouldBe([first, second]);

    [Then("the read answers only the order {string}")]
    public void ThenTheReadAnswersOnlyTheOrder(string only) => AnsweredKeys().ShouldBe([only]);

    [Then("the read fails saying {string}")]
    public void ThenTheReadFailsSaying(string reason)
    {
        var read = _scenario.Read.ShouldNotBeNull();
        read.IsFailure.ShouldBeTrue();
        read.Code.ShouldBeOfType<GraphDataSetRunFailedCode>();
        read.CurrentMessage.ShouldNotBeNull().ShouldContain(reason);
    }

    private IEnumerable<string> AnsweredKeys()
    {
        var read = _scenario.Read.ShouldNotBeNull();
        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        return read.Value.ShouldNotBeNull().Select(row => (string)row["Key"]!).Order(StringComparer.Ordinal);
    }

    private static GraphDataSetConfiguration Joined()
    {
        var graph = new GraphDataSetConfiguration { Name = "OrderRefunds", Implementation = "Graph", FieldsOutComponent = "join", FieldsOutOutput = "output" };
        graph.Components.Add(new GraphDataSetComponentConfiguration { Name = "orders", ComponentType = "DataSetSource", DataSetName = "Orders", BatchSize = 2 });
        graph.Components.Add(new GraphDataSetComponentConfiguration { Name = "refunds", ComponentType = "DataSetSource", DataSetName = "Refunds", BatchSize = 2 });
        var join = new GraphDataSetComponentConfiguration { Name = "join", ComponentType = "MergeJoin", JoinKind = "Inner", RightPrefix = "r_", BatchSize = 2 };
        join.Columns.Add(new GraphDataSetComponentColumnConfiguration { SettingName = "leftKeys", Ordinal = 0, ColumnName = "Key" });
        join.Columns.Add(new GraphDataSetComponentColumnConfiguration { SettingName = "rightKeys", Ordinal = 0, ColumnName = "Key" });
        graph.Components.Add(join);
        graph.Links.Add(new GraphDataSetLinkConfiguration { FromComponent = "orders", FromOutput = "output", ToComponent = "join", ToInput = "left" });
        graph.Links.Add(new GraphDataSetLinkConfiguration { FromComponent = "refunds", FromOutput = "output", ToComponent = "join", ToInput = "right" });
        return graph;
    }

    // A gateway that serves each data set the keys the scenario states for it.
    private IDataGateway Gateway()
    {
        var gateway = new Mock<IDataGateway>(MockBehavior.Strict);
        gateway.As<IPushdownPlanningGateway>();
        gateway
            .Setup(g => g.OpenRecordSource(It.IsAny<IDataCommand>(), It.IsAny<DataSetTarget>(), It.IsAny<CancellationToken>()))
            .Returns((IDataCommand _, DataSetTarget target, CancellationToken _) =>
                Task.FromResult(Serve(string.Equals(target.DataSet, "Orders", StringComparison.Ordinal) ? _scenario.Orders : _scenario.Refunds)));
        return gateway.Object;
    }

    private static IGenericResult<IRecordSource<DataRecord>> Serve(IReadOnlyList<string> keys)
    {
        IReadOnlyList<IReadOnlyDictionary<string, object?>> rows =
            [.. keys.Select(key => (IReadOnlyDictionary<string, object?>)new Dictionary<string, object?>(StringComparer.Ordinal) { ["Key"] = key })];
        return GenericResult<IRecordSource<DataRecord>>.Success(new RowListRecordSource(RowListRecordSource.SchemaOfRows(rows), rows));
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Steps;

/// <summary>The steps of a Federated or Graph data set's federation options through the configuration save and read (FDW-8295).</summary>
[Binding]
internal sealed class FederationOptionSteps
{
    private readonly FederationOptionScenario _scenario;

    public FederationOptionSteps(FederationOptionScenario scenario)
    {
        _scenario = scenario;
    }

    private IDataSetImplementationConfiguration DataSet
        => _scenario.DataSet ?? throw new InvalidOperationException("The scenario saves a data set before a Given step states one.");

    [Given("a Federated data set that states no federation option")]
    public void FederatedWithNone() => _scenario.DataSet = NewFederated([]);

    [Given("a Federated data set that states the federation options:")]
    public void Federated(DataTable options) => _scenario.DataSet = NewFederated(Options(options));

    [Given("a Graph data set that states the federation options:")]
    public void Graph(DataTable options) => _scenario.DataSet = new GraphDataSetConfiguration
    {
        Id = Guid.CreateVersion7(),
        Name = "ScenarioGraph",
        Implementation = "Graph",
        FederationOptions = Options(options),
    };

    [When("it is saved")]
    public async Task Save() => _scenario.Saved = await _scenario.Store.Save(DataSet, TestContext.Current.CancellationToken);

    [Given("it has been saved")]
    public async Task HasBeenSaved()
    {
        await Save();
        SaveSucceeds();
    }

    [When("it is saved again stating the federation options:")]
    public async Task SaveAgain(DataTable table)
    {
        var options = Options(table);
        OptionsOf(DataSet).Clear();
        foreach (var option in options)
            OptionsOf(DataSet).Add(option);

        await Save();
    }

    [When("it is read with its children")]
    public async Task Read() => _scenario.Read = await _scenario.Store.Read(DataSet, TestContext.Current.CancellationToken);

    [Then("the save succeeds")]
    public void SaveSucceeds()
    {
        var saved = _scenario.Saved.ShouldNotBeNull("The scenario checks a save before it saves.");
        saved.IsSuccess.ShouldBeTrue(saved.CurrentMessage);
    }

    [Then("the read succeeds")]
    public void ReadSucceeds()
    {
        var read = _scenario.Read.ShouldNotBeNull("The scenario checks a read before it reads.");
        read.HasSucceeded(out var readValue).ShouldBeTrue(read.CurrentMessage);
        readValue.ShouldNotBeNull("The read found no data set.");
    }

    [Then("no federation option row is current")]
    public void NoCurrentRow() => _scenario.Store.CurrentOptions(DataSet).ShouldBeEmpty();

    [Then("the current federation option rows are, under the data set's current row:")]
    public void CurrentRows(DataTable options)
    {
        var rows = _scenario.Store.CurrentOptions(DataSet);
        Pairs(rows.Select(row => (row.Option, row.Value))).ShouldBe(Pairs(Expected(options)));

        var owner = _scenario.Store.CurrentRowId(DataSet);
        rows.ShouldAllBe(row => Equals(row.Owner, owner));
    }

    [Then("the data set read states no federation option")]
    public void ReadStatesNone() => OptionsOf(ReadDataSet()).ShouldBeEmpty();

    [Then("the data set read states the federation options:")]
    public void ReadStates(DataTable options)
        => Pairs(OptionsOf(ReadDataSet()).Select(option => (option.OptionName, option.OptionValue))).ShouldBe(Pairs(Expected(options)));

    private IDataSetImplementationConfiguration ReadDataSet()
        => _scenario.Read.ShouldNotBeNull("The scenario checks a read before it reads.").ShouldHaveSucceeded().ShouldNotBeNull("The read found no data set.");

    private static FederatedDataSetConfiguration NewFederated(List<DataSetFederationOptionConfiguration> options) => new()
    {
        Id = Guid.CreateVersion7(),
        Name = "ScenarioFederated",
        Implementation = "Federated",
        FederationOptions = options,
    };

    // Each row states an option the save writes as a new child; its Id is given by the save.
    private static List<DataSetFederationOptionConfiguration> Options(DataTable table)
        => [.. Expected(table).Select(pair => new DataSetFederationOptionConfiguration { Name = pair.Option, OptionName = pair.Option, OptionValue = pair.Value })];

    private static IEnumerable<(string Option, string Value)> Expected(DataTable table) => table.Rows.Select(row => (row["option"], row["value"]));

    private static List<string> Pairs(IEnumerable<(string Option, string Value)> pairs)
        => [.. pairs.Select(pair => $"{pair.Option}={pair.Value}").Order(StringComparer.Ordinal)];

    private static IList<DataSetFederationOptionConfiguration> OptionsOf(IDataSetImplementationConfiguration dataSet) => dataSet switch
    {
        FederatedDataSetConfiguration federated => federated.FederationOptions,
        GraphDataSetConfiguration graph => graph.FederationOptions,
        _ => throw new InvalidOperationException($"A '{dataSet.GetType().Name}' data set states no federation options."),
    };
}

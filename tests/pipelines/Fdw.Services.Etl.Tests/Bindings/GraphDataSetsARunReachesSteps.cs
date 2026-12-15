using System;
using System.Threading;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Results;
using Moq;
using Reqnroll;
using Shouldly;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of GraphDataSetsARunReaches.feature (FDW-8269): Graph data sets, Variations and the data sets they nest, as the start of a run judges
/// them. The steps the features share (stores, connections, roles, the start and its answer) are in <see cref="DataSetSourcesARunReachesSteps"/>.
/// </summary>
[Binding]
internal sealed class GraphDataSetsARunReachesSteps(DataSetSourcesARunReachesScenario scenario)
{
    [Given("the Graph data set {string} has a component that reads the container {string}.{string} of {string}")]
    public void GivenAGraphReadsAContainer(string dataSet, string path, string container, string store)
        => Graph(dataSet).Components.Add(new GraphDataSetComponentConfiguration
        {
            Name = "read " + container, ComponentType = "ContainerSource", DataStoreName = store, PathName = path, ContainerName = container,
        });

    [Given("the Graph data set {string} has a component that selects from the data store {string}")]
    public void GivenAGraphSelectsFromAStore(string dataSet, string store)
        => Graph(dataSet).Components.Add(new GraphDataSetComponentConfiguration { Name = "select " + store, ComponentType = "SqlSource", DataStoreName = store });

    [Given("the Graph data set {string} has a component that reads the data set {string}")]
    public void GivenAGraphReadsADataSet(string dataSet, string read)
        => Graph(dataSet).Components.Add(new GraphDataSetComponentConfiguration { Name = "read " + read, ComponentType = "DataSetSource", DataSetName = read });

    [Given("the Graph data set {string} intends to read the data store {string}")]
    public void GivenAGraphIntendsToReadAStore(string dataSet, string store)
        => Graph(dataSet).Intents.Add(new GraphDataSetIntentConfiguration { Id = Guid.CreateVersion7(), IntentKind = "DataStore", DataStoreName = store, Ordinal = 1 });

    // A Graph data set with no component and no field fed by one: abstract, so the read refuses it (GraphDataSetType, GraphDataSetNotBound).
    [Given("the Graph data set {string} is not bound")]
    public void GivenAGraphThatIsNotBound(string dataSet) => _ = Graph(dataSet);

    [Given("the Variation {string} views the data set {string}")]
    public void GivenAVariation(string variation, string viewed)
        => scenario.Stored(new VariationDataSetConfiguration
        {
            Id = Guid.CreateVersion7(), Name = variation, Implementation = "Variation", VariationName = variation, SourceDataSetName = viewed,
            BaseDataSetId = Guid.CreateVersion7(),
        });

    // How the data set provider says a data set is not there for the caller: a success that holds nothing.
    [Given("the data set {string} is not visible to the caller")]
    public void GivenTheDataSetIsNotVisible(string dataSet)
        => scenario.DataSets.Setup(p => p.Get(dataSet, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataSetImplementationConfiguration>.Success(default!));

    [Given("the lookup of the data set {string} breaks")]
    public void GivenTheDataSetLookupBreaks(string dataSet)
        => scenario.DataSets.Setup(p => p.Get(dataSet, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataSetImplementationConfiguration>.Failure(new GenericMessage(MessageSeverity.Error, "the lookup broke")));

    [Given("the nesting check of {string} answers {string}")]
    public void GivenTheNestingCheckAnswers(string dataSet, string code)
        => scenario.Nesting.Setup(n => n.Check(dataSet, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Failure(DataServiceResultCodes.ByName(code)));

    [Given("the container {string}.{string} of {string} is visible to the caller")]
    public void GivenTheContainerIsVisible(string path, string container, string store)
        => scenario.DataStores.Setup(p => p.Get(store, path, container, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataContainer>.Success(Mock.Of<IDataContainer>()));

    [Then("the run may not start, with the data code {string}")]
    public void ThenTheRunMayNotStartWithTheDataCode(string code)
    {
        var answer = scenario.Answer.ShouldNotBeNull();
        answer.IsFailure.ShouldBeTrue();
        answer.Code.ShouldBeSameAs(DataServiceResultCodes.ByName(code));
    }

    // The Graph data set of that name, made and stored the first time a step states it, then added to by later steps.
    private GraphDataSetConfiguration Graph(string name)
    {
        if (scenario.DataSetsByName.TryGetValue(name, out var stored) && stored is GraphDataSetConfiguration graph)
        {
            return graph;
        }

        var made = new GraphDataSetConfiguration { Id = Guid.CreateVersion7(), Name = name, Implementation = "Graph" };
        scenario.Stored(made);
        return made;
    }
}

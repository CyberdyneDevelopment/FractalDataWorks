using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Results;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of DataSetSourcesARunReaches.feature (FDW-8247): what the start of a run judges for each source of a data set it reads or writes.
/// The read takes a source from the data store it states, on the connection that serves the store, so that is what the start judges.
/// </summary>
[Binding]
internal sealed class DataSetSourcesARunReachesSteps(DataSetSourcesARunReachesScenario scenario)
{
    [Given("the data store {string} is served by the connection {string}")]
    public void GivenTheStoreIsServedBy(string store, string connection) => Store(store, scenario.IdOf(connection));

    [Given("the data store {string} is served by no connection")]
    public void GivenTheStoreIsServedByNone(string store) => Store(store, Guid.Empty);

    [Given("the connection {string} is visible to the caller")]
    public void GivenTheConnectionIsVisible(string connection)
    {
        var found = new Mock<IConnectionImplementationConfiguration>();
        found.SetupProperty(c => c.Name, connection);
        scenario.Connections.Setup(p => p.Get(scenario.IdOf(connection), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(found.Object));
        scenario.Connections.Setup(p => p.Get(connection, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(found.Object));
    }

    // How the connection provider says a connection is not there for the caller: a success that holds nothing.
    [Given("the connection {string} is not visible to the caller")]
    public void GivenTheConnectionIsNotVisible(string connection)
    {
        scenario.Connections.Setup(p => p.Get(scenario.IdOf(connection), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(default!));
        scenario.Connections.Setup(p => p.Get(connection, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(default!));
    }

    [Given("the lookup of the connection {string} breaks")]
    public void GivenTheConnectionLookupBreaks(string connection)
        => scenario.Connections.Setup(p => p.Get(scenario.IdOf(connection), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Failure(new GenericMessage(MessageSeverity.Error, "the lookup broke")));

    [Given("the data set {string} has one source, {string}, that states the data store {string} and no connection")]
    public void GivenAStoreOnlySource(string dataSet, string source, string store) => DataSet(dataSet, source, store, string.Empty);

    [Given("the data set {string} has one source, {string}, that states the data store {string} and the connection {string}")]
    public void GivenAStoreAndConnectionSource(string dataSet, string source, string store, string connection) => DataSet(dataSet, source, store, connection);

    [Given("the data set {string} has one source, {string}, that states the connection {string} and no data store")]
    public void GivenAConnectionOnlySource(string dataSet, string source, string connection) => DataSet(dataSet, source, string.Empty, connection);

    [Given("the data set {string} has one source, {string}, that states no data store and no connection")]
    public void GivenASourceThatStatesNeither(string dataSet, string source) => DataSet(dataSet, source, string.Empty, string.Empty);

    [Given("the run acts with roles that carry {string}, {string} and {string}")]
    public void GivenTheRolesCarryThree(string first, string second, string third) => Carry(first, second, third);

    [Given("the run acts with roles that carry {string} and {string}")]
    public void GivenTheRolesCarryTwo(string first, string second) => Carry(first, second);

    // A server that states no DescriptionLanguage: any read that fills member text fails with the description reader's own code.
    // The record-only read (WithoutFilledMembers) is untouched, so a run-path read goes through and the start reaches its answer.
    [Given("the server states no DescriptionLanguage, so a read that fills member text fails")]
    public void GivenTheServerStatesNoDescriptionLanguage()
        => scenario.DataSets
            .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<int>(), It.Is<ConfigurationReadOptions>(o => o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataSetImplementationConfiguration>.Failure(
                new GenericMessage(MessageSeverity.Error, "a read that fills member text needs a DescriptionLanguage, which the server does not state")));

    [When("a run that reads the data set {string} is started")]
    public Task WhenARunReads(string dataSet) => Start(new ReachedDataSet(dataSet, false));

    [When("a run that writes the data set {string} is started")]
    public Task WhenARunWrites(string dataSet) => Start(new ReachedDataSet(dataSet, true));

    [When("a pipeline that a step of the run starts reads the data set {string}")]
    public Task WhenAStepStartsAPipeline(string dataSet) => scenario.StartChild("Step:Execute", false, dataSet);

    [When("a pipeline that an orchestration node of the run starts reads the data set {string}")]
    public Task WhenANodeStartsAPipeline(string dataSet) => scenario.StartChild("Node:Nightly", true, dataSet);

    [Then("the pipeline is started")]
    public void ThenThePipelineIsStarted() => scenario.Runs.Verify(r => r.Start(It.IsAny<PipelineStart>(), It.IsAny<CancellationToken>()), Times.Once);

    [Then("the pipeline is not started")]
    public void ThenThePipelineIsNotStarted() => scenario.Runs.Verify(r => r.Start(It.IsAny<PipelineStart>(), It.IsAny<CancellationToken>()), Times.Never);

    [Then("the run may start")]
    public void ThenTheRunMayStart()
    {
        var answer = scenario.Answer.ShouldNotBeNull();
        answer.IsSuccess.ShouldBeTrue(answer.CurrentMessage);
    }

    [Then("the run may not start, the reason saying {string}")]
    public void ThenTheRunMayNotStart(string words) => Refused("PipelineRunRefused").ShouldContain(words);

    // The connection that serves the store is given by its id: a caller who cannot see it is not told its name.
    [Then("the run may not start, the reason naming the connection of the data store {string}")]
    public void ThenTheReasonGivesTheStoresConnection(string store)
    {
        var reason = Refused("PipelineRunRefused");
        reason.ShouldContain($"connection {scenario.StoreConnections[store]} of data store '{store}' is not visible to the caller");
    }

    [Then("the run may not start, with the code {string} and the reason saying {string}")]
    public void ThenTheRunMayNotStartWithTheCode(string code, string words) => Refused(code).ShouldContain(words);

    [Then("the run's start fails with {string} and is not a refusal")]
    public void ThenTheStartFails(string words)
    {
        var answer = scenario.Answer.ShouldNotBeNull();
        answer.IsFailure.ShouldBeTrue();
        answer.Code.ShouldNotBeSameAs(EtlResultCodes.ByName("PipelineRunRefused"));
        answer.Code.ShouldNotBeSameAs(EtlResultCodes.ByName("PipelineRunSourceNamesNoDataStore"));
        answer.CurrentMessage.ShouldNotBeNull().ShouldContain(words);
    }

    private void Store(string store, Guid connection)
    {
        scenario.StoreConnections[store] = connection;
        scenario.DataStores.Setup(p => p.GetReference(store, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreReference>.Success(new DataStoreReference(store, connection, false)));
    }

    private void DataSet(string name, string source, string store, string connection)
    {
        // A Simple data set: its kind states what it reads (FDW-8269), so the record states its kind as a stored one does.
        var dataSet = new Mock<IDataSetImplementationConfiguration>();
        dataSet.SetupGet(d => d.Name).Returns(name);
        dataSet.SetupGet(d => d.Implementation).Returns("Simple");
        dataSet.SetupGet(d => d.Sources).Returns(
            [new DataSetSourceConfiguration { SourceName = source, Name = source, SourceKind = "DataStore", DataStoreName = store, ConnectionName = connection }]);
        scenario.Stored(dataSet.Object);
    }

    private void Carry(params string[] permissions)
        => scenario.Grants.Setup(g => g.Get(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyCollection<string>>.Success(permissions));

    private Task Start(ReachedDataSet dataSet) => scenario.Start(new PipelineReach("Landing", [dataSet], []) { PipelineId = Guid.CreateVersion7() });

    // The refusal's code, and every message it carries, joined.
    private string Refused(string code)
    {
        var answer = scenario.Answer.ShouldNotBeNull();
        answer.IsFailure.ShouldBeTrue();
        answer.Code.ShouldBeSameAs(EtlResultCodes.ByName(code));
        return string.Join(" | ", answer.Messages.Select(message => message.Message));
    }
}

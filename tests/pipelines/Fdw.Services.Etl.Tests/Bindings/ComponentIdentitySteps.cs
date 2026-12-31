using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Etl.Evaluations;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Endpoints;
using Fdw.Operations.Evaluations;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;

namespace Fdw.Services.Etl.Tests.Bindings;

[Binding]
internal sealed class ComponentIdentitySteps(ComponentIdentityScenario scenario)
{
    private const string Store = "PlatformConfiguration";

    [Given("a stored graph with the components {string} and {string}")]
    public void GivenAStoredGraph(string first, string second)
    {
        scenario.Stored.Components.Add(new PipelineComponentConfiguration { Name = first, ComponentType = "UnionAll" });
        scenario.Stored.Components.Add(new PipelineComponentConfiguration { Name = second, ComponentType = "UnionAll" });
    }

    [When("the stored graph is read")]
    public void WhenTheGraphIsRead() => scenario.Read = GraphPayloadWriter.Write(scenario.Stored);

    [Then("each component read states its stored id")]
    public void ThenEachStatesItsId() =>
        scenario.Read.ShouldNotBeNull().Components.Select(component => component.Id)
            .ShouldBe(scenario.Stored.Components.Select(component => (Guid?)component.Id));

    [When("a graph with the components {string} and {string} is written over it, each stating an id of its own")]
    public void WhenAGraphIsWrittenOverIt(string first, string second)
    {
        var payload = new GraphPayload { Name = "load" };
        foreach (var name in new[] { first, second })
        {
            var stated = Guid.CreateVersion7();
            scenario.Stated.Add(stated);
            payload.Components.Add(new GraphComponentPayload { Id = stated, Name = name, Kind = "UnionAll" });
        }

        scenario.Written = GraphPayloadReader.ReadDraft(payload, scenario.Stored.Id, [], NullLogger.Instance).ShouldHaveSucceeded().ShouldNotBeNull();
        GraphComponentIdentity.Keep(scenario.Stored, scenario.Written);
    }

    [Then("the written component {string} has the stored id of {string}")]
    public void ThenItHasTheStoredId(string written, string stored) =>
        Written(written).ShouldBe(scenario.Stored.Components.Single(component => string.Equals(component.Name, stored, StringComparison.Ordinal)).Id);

    [Then("the written component {string} has an id that was neither stored nor stated")]
    public void ThenItHasANewId(string written)
    {
        var id = Written(written);

        id.ShouldNotBe(Guid.Empty);
        scenario.Stored.Components.Select(component => component.Id).ShouldNotContain(id);
        scenario.Stated.ShouldNotContain(id);
    }

    [Given("the pipeline domain with the release of component evaluations")]
    public void GivenThePipelineDomain() =>
        scenario.Domain = new PipelineServiceConfigurationProvider(
            NullLogger<PipelineServiceConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>().Object, Store, "pipe", "Pipeline",
            new UnavailablePlacement(), new Mock<IDescriptionWriter>().Object, new Mock<IDescriptionReader>().Object,
            new Mock<Fdw.Services.Descriptions.IDescriptionQueries>().Object,
            [new ComponentEvaluationRelease(new EvaluationSubjectRelease(Store))], new Fdw.Services.Configuration.UnavailableAppLinks(), new Mock<Fdw.Services.Pipelines.IPipelineChangeRight>(MockBehavior.Strict).Object, Mock.Of<Fdw.Services.Configuration.IRunContentSaveGate>(gate => gate.Admits(It.IsAny<Fdw.Services.Configuration.RunContentChange>(), It.IsAny<System.Threading.CancellationToken>()) == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded())));

    [Then("it asks to hear of removed pipeline components")]
    public void ThenItAsksToHearOfComponents() =>
        scenario.Domain.ShouldNotBeNull().ObservedChildTypes.ShouldBe([typeof(PipelineComponentConfiguration)]);

    [Given("a unit of work over a store that holds component evaluations")]
    public Task GivenAUnit() => Begin(Result<ConfigurationWriteResult>.Succeeded(new ConfigurationWriteResult([], null)));

    [Given("a unit of work over a store that refuses the write")]
    public Task GivenARefusingUnit() =>
        Begin(Failure.From(RunEvaluationLog<ComponentIdentitySteps>.ReportFailed(NullLogger<ComponentIdentitySteps>.Instance, "the store", "it refused")));

    [When("the domain is told that two components were removed")]
    public async Task WhenComponentsAreRemoved() =>
        scenario.Released = await scenario.Domain.ShouldNotBeNull().Removed(
            typeof(PipelineComponentConfiguration), [.. scenario.Removed], scenario.Unit.ShouldNotBeNull(), TestContext.Current.CancellationToken);

    [Then("the release succeeds")]
    public void ThenTheReleaseSucceeds() => scenario.Released.ShouldNotBeNull().IsSuccess.ShouldBeTrue(scenario.Released?.CurrentMessage);

    [Then("the release fails")]
    public void ThenTheReleaseFails() => scenario.Released.ShouldNotBeNull().IsFailure.ShouldBeTrue();

    [Then("the unit retires, marked deleted, the evaluation links of each removed component")]
    public void ThenTheLinksAreRetired()
    {
        scenario.Sent.ShouldAllBe(write => write.Target == new DataStoreTarget(Store, "pipe", "PipelineComponentEvaluation"));
        var closed = scenario.Sent.Select(write => write.Command).Cast<ConfigurationRetireCommand>().ToList();
        closed.ShouldAllBe(command => command.MarkDeleted);
        closed.Select(command => command.FieldValues.ShouldNotBeNull()["SubjectId"]).ShouldBe(scenario.Removed.Select(id => (object?)id));
    }

    [Then("one write was tried")]
    public void ThenOneWriteWasTried() => scenario.Sent.ShouldHaveSingleItem();

    private Guid Written(string name) =>
        scenario.Written.ShouldNotBeNull().Components.Single(component => string.Equals(component.Name, name, StringComparison.Ordinal)).Id;

    // A unit over a store that declares the component evaluations; every write is noted and answered as stated.
    private async Task Begin(Result<ConfigurationWriteResult> answer)
    {
        var transaction = new Mock<IDataGatewayTransaction>();
        transaction
            .Setup(t => t.Execute<ConfigurationWriteResult>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, target, _) => scenario.Sent.Add((command, target)))
            .ReturnsAsync(answer);

        var path = new Mock<IDataNodePath>();
        path.Setup(p => p.Container("PipelineComponentEvaluation")).Returns(Result<IDataContainer>.Succeeded(new Mock<IDataContainer>().Object));
        var store = new Mock<IDataStore>();
        store.SetupGet(s => s.Name).Returns(Store);
        store.Setup(s => s.Path("pipe")).Returns(Result<IDataNodePath>.Succeeded(path.Object));

        var gateway = new Mock<IConfigurationGateway>();
        gateway.SetupGet(g => g.DataStores).Returns(new List<IDataStore> { store.Object });
        gateway
            .Setup(g => g.BeginTransaction(Store, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataGatewayTransaction>.Succeeded(transaction.Object));

        var begun = await ConfigurationWriteScope.Begin(gateway.Object, Store, NullLogger<ComponentIdentitySteps>.Instance, TestContext.Current.CancellationToken);
        scenario.Unit = begun.ShouldHaveSucceeded().ShouldNotBeNull();
    }
}

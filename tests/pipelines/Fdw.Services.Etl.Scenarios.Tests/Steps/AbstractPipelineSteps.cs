using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>Steps of the abstract pipeline scenarios (FDW-8724).</summary>
[Binding]
internal sealed class AbstractPipelineSteps(ScenarioState state, AbstractPipelineState pipeline)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private Task<Answer> Send(HttpMethod method, string route, object? body) => state.SendAsync(method, route, body, Cancel);

    // The intended-flow routes are served by the ETL host only: the API host has no proxy for them.
    private Task<Answer> SendToEtl(HttpMethod method, string route, object? body) =>
        state.SendAsync(method, route, body, Cancel, addressVariable: ScenarioHost.EtlAddressVariable);

    private async Task Make(object[] components, object[] flows)
    {
        pipeline.Name = "scn-abstract-" + state.Suffix;
        var organization = await HostCalls.OrganizationId(state, Cancel).ConfigureAwait(false);
        pipeline.Last = await Send(HttpMethod.Post, "/pipelines/graph", AbstractPipelineBodies.Graph(pipeline.Name, organization, components, flows)).ConfigureAwait(false);
    }

    [Given("a person who may write pipelines")]
    public static void PersonWritingPipelines() => _ = ScenarioHost.Required(ScenarioHost.TokenVariable);

    [When("the person makes an abstract pipeline that reads the data store {string} and writes the data set {string}")]
    public Task MakeAbstract(string store, string dataSet) => Make(
        [],
        [AbstractPipelineBodies.Flow("Reads", "DataStore", null, store, null, null), AbstractPipelineBodies.Flow("Writes", "DataSet", dataSet, null, null, null)]);

    [Given("an abstract pipeline that reads the data store {string} and writes the data set {string}")]
    public async Task AbstractMade(string store, string dataSet)
    {
        await MakeAbstract(store, dataSet).ConfigureAwait(false);
        pipeline.Answered.Status.ShouldBe(201, pipeline.Answered.Body);
        pipeline.Id = await PipelineId().ConfigureAwait(false);
    }

    // The create answer and the graph read are the graph (GraphPayload) and hold no pipeline id; the pipeline's own record, read by name, does.
    private async Task<string?> PipelineId()
    {
        var answer = await state.ExpectAsync(HttpMethod.Post, "/pipelines/get", new { name = pipeline.Made }, [200], Cancel).ConfigureAwait(false);
        using var detail = answer.Json();
        return detail.RootElement.GetProperty("id").GetString();
    }

    [When("the person makes a graph pipeline that has no components and states no intended flows")]
    public Task MakeEmpty() => Make([], []);

    [When("the person makes a pipeline that has one component and states an intended flow")]
    public Task MakeBeside() => Make([AbstractPipelineBodies.Source()], [AbstractPipelineBodies.Flow("Reads", "DataStore", null, "PlannedOrders", null, null)]);

    [When("the person starts the pipeline")]
    public async Task Start() =>
        pipeline.Last = await Send(HttpMethod.Post, "/etl/trigger/pipeline", ScenarioBodies.Run(pipeline.Made)).ConfigureAwait(false);

    [When("the person adds a flow that reads the container {string} of the path {string} of the data store {string}")]
    public async Task AddContainerFlow(string container, string path, string store)
    {
        pipeline.Last = await SendToEtl(HttpMethod.Post, $"/pipelines/{pipeline.Made}/intended-flows", AbstractPipelineBodies.Flow("Reads", "Container", null, store, path, container)).ConfigureAwait(false);
        if (pipeline.Last.Status == 201)
        {
            using var added = pipeline.Last.Json();
            pipeline.AddedFlow = added.RootElement.GetProperty("intendedFlows")[2].GetProperty("id").GetString();
        }
    }

    [When("the person adds a flow that reads a data store and names a container as well")]
    public async Task AddOverNamedFlow() =>
        pipeline.Last = await SendToEtl(HttpMethod.Post, $"/pipelines/{pipeline.Made}/intended-flows", AbstractPipelineBodies.Flow("Reads", "DataStore", null, "PlannedOrders", null, "Orders")).ConfigureAwait(false);

    [When("the person removes that flow")]
    public async Task RemoveFlow() =>
        pipeline.Last = await SendToEtl(HttpMethod.Delete, $"/pipelines/{pipeline.Made}/intended-flows/{pipeline.AddedFlow}", null).ConfigureAwait(false);

    [When("the person replaces the graph with one component and no intended flows")]
    public async Task Replace()
    {
        var organization = await HostCalls.OrganizationId(state, Cancel).ConfigureAwait(false);
        pipeline.Last = await Send(HttpMethod.Patch, $"/pipelines/{pipeline.Made}/graph", AbstractPipelineBodies.Graph(pipeline.Made, organization, [AbstractPipelineBodies.Source()], [])).ConfigureAwait(false);
    }

    [Then("the pipeline answer is {int}")]
    public void AnswerIs(int status) => pipeline.Answered.Status.ShouldBe(status, pipeline.Answered.Body);

    [Then("the pipeline answer carries the code {string}")]
    public void AnswerCarries(string code) => pipeline.Answered.Body.ShouldContain(code, Case.Sensitive, pipeline.Answered.Body);

    [Then("the pipeline is abstract and states {int} intended flows")]
    public async Task IsAbstract(int flows)
    {
        var answer = await state.ExpectAsync(HttpMethod.Get, $"/pipelines/{pipeline.Made}/graph", null, [200], Cancel).ConfigureAwait(false);
        using var graph = answer.Json();
        graph.RootElement.GetProperty("isAbstract").GetBoolean().ShouldBeTrue(answer.Body);
        graph.RootElement.GetProperty("intendedFlows").GetArrayLength().ShouldBe(flows, answer.Body);
    }

    [Then("reading the pipeline's graph shows the same {int} intended flows")]
    public Task ShowsFlows(int flows) => IsAbstract(flows);

    [Then("the pipeline keeps its id and is real with no intended flows")]
    public async Task IsReal()
    {
        (await PipelineId().ConfigureAwait(false)).ShouldBe(pipeline.Id);
        var answer = await state.ExpectAsync(HttpMethod.Get, $"/pipelines/{pipeline.Made}/graph", null, [200], Cancel).ConfigureAwait(false);
        using var graph = answer.Json();
        graph.RootElement.GetProperty("isAbstract").GetBoolean().ShouldBeFalse(answer.Body);
        graph.RootElement.GetProperty("intendedFlows").GetArrayLength().ShouldBe(0, answer.Body);
        graph.RootElement.GetProperty("components").GetArrayLength().ShouldBe(1, answer.Body);
    }
}

using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>
/// The steps of FDW-8269's Graph data set host proof (GraphDataSetRead.feature): a Graph data set validated, saved and read back with its graph
/// (FDW-8295's Graph half), then read by a run, and a run refused at the start for its roles. The file data store, the pipeline, the run and its
/// counts are the file join's steps (FileJoinSteps); FileJoinHooks removes the data set and the store afterwards, the shared hook the pipeline.
/// </summary>
[Binding]
internal sealed class GraphDataSetSteps(ScenarioState state, FileJoinState files, GraphDataSetState graph)
{
    private const string Source = "read";
    private const string Keep = "keep";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    // The body is validated first: the validate route runs the same draft check the save runs and lists every problem with its path, so a refused
    // save says why in one run instead of one refusal at a time.
    [Given("a Graph data set over JoinOrders that the host validates as sound and saves")]
    public async Task GivenAGraphDataSet()
    {
        var name = "scn-graph-" + state.Suffix;
        var store = files.DataStore ?? throw new InvalidOperationException("The scenario makes its data set before its data store.");
        var body = GraphDataSetBodies.DataSet(name, store);

        var validated = await state.ExpectAsync(HttpMethod.Post, "/datasets/graph/validate", body, [200], Cancel).ConfigureAwait(false);
        using (var json = validated.Json())
        {
            json.RootElement.GetProperty("isValid").GetBoolean().ShouldBeTrue($"The host finds the Graph data set body unsound: {validated.Body}");
        }

        _ = await state.ExpectAsync(HttpMethod.Post, "/datasets/graph", body, [201], Cancel).ConfigureAwait(false);
        files.DataSet = name;
    }

    // The data set states its first field as OrderId, fed by the output field Id: before FDW-8516 a read answered no OrderId, and a run read it as null.
    [Given("a Graph data set over JoinOrders whose field OrderId is fed by the output field Id")]
    public async Task GivenARenamedGraphDataSet()
    {
        var name = "scn-graphrenamed-" + state.Suffix;
        var store = files.DataStore ?? throw new InvalidOperationException("The scenario makes its data set before its data store.");
        var body = GraphDataSetBodies.RenamedDataSet(name, store);

        var validated = await state.ExpectAsync(HttpMethod.Post, "/datasets/graph/validate", body, [200], Cancel).ConfigureAwait(false);
        using (var json = validated.Json())
        {
            json.RootElement.GetProperty("isValid").GetBoolean().ShouldBeTrue($"The host finds the Graph data set body unsound: {validated.Body}");
        }

        _ = await state.ExpectAsync(HttpMethod.Post, "/datasets/graph", body, [201], Cancel).ConfigureAwait(false);
        files.DataSet = name;
    }

    // The condition is stated in the pipeline's condition language: the order's OrderId is the file's Id column, which holds 1, 2 and 3.
    [When("a pipeline reads the data set and keeps the rows whose OrderId is {string}")]
    public async Task WhenAPipelineKeepsTheRows(string value)
    {
        var name = "scn-graphkeep-" + state.Suffix;
        var dataSet = files.DataSet ?? throw new InvalidOperationException("The scenario runs its pipeline before it made its data set.");
        _ = await state.ExpectAsync(
            HttpMethod.Post, "/pipelines/graph",
            GraphDataSetBodies.ReadAndKeepPipeline(name, await HostCalls.OrganizationId(state, Cancel).ConfigureAwait(false), Source, Keep, dataSet, $"{GraphDataSetBodies.RenamedField} == \"{value}\""),
            [201], Cancel).ConfigureAwait(false);

        // Kept before the run, so the shared hook removes the pipeline even when the run fails.
        state.Pipeline = new Subject("Pipeline", name, Guid.Empty);
        state.Run = await HostCalls.RunToItsEnd(state, name, Cancel).ConfigureAwait(false);
    }

    // Read back whole (the route reads the data set's whole aggregate): the component and the fields out are children of the record, the read that
    // failed before FDW-8295 for every Graph data set.
    [Then("the Graph data set reads back with its one component and its two fields out")]
    public async Task ThenItReadsBackWithItsGraph()
    {
        var name = files.DataSet ?? throw new InvalidOperationException("The scenario reads its data set before it made one.");
        var answer = await state.ExpectAsync(HttpMethod.Get, $"/datasets/graph/{name}/graph", null, [200], Cancel).ConfigureAwait(false);
        using var json = answer.Json();
        var components = json.RootElement.GetProperty("components").EnumerateArray().Select(component => component.GetProperty("name").GetString()).ToList();
        components.Count.ShouldBe(1, $"The Graph data set's components as read back: {answer.Body}");
        components[0].ShouldBe(GraphDataSetBodies.Component, answer.Body);
        json.RootElement.GetProperty("fieldsOut").GetArrayLength().ShouldBe(2, $"The Graph data set's fields out as read back: {answer.Body}");
        json.RootElement.GetProperty("fieldsOutComponent").GetString().ShouldBe(GraphDataSetBodies.Component, answer.Body);
    }

    // Started with a role the person holds that carries datasets:read and datastores:read and not connections:read: the start judges the
    // connection that serves the store the Graph data set's component reads (FDW-8269) and refuses before any run is recorded.
    [When("a pipeline that reads the data set is started with a role that does not carry connections:read")]
    public async Task WhenStartedWithoutConnections()
    {
        var name = "scn-graphrun-" + state.Suffix;
        var dataSet = files.DataSet ?? throw new InvalidOperationException("The scenario runs its pipeline before it made its data set.");
        _ = await state.ExpectAsync(
            HttpMethod.Post, "/pipelines/graph", FileJoinBodies.Pipeline(name, await HostCalls.OrganizationId(state, Cancel).ConfigureAwait(false), Source, dataSet), [201], Cancel)
            .ConfigureAwait(false);

        // Kept before the start, so the shared hook removes the pipeline whatever the start answers.
        state.Pipeline = new Subject("Pipeline", name, Guid.Empty);
        graph.Start = await state.SendAsync(
            HttpMethod.Post,
            "/etl/trigger/pipeline",
            new { pipelineName = name, triggerSource = "Manual", runRoles = ScenarioHost.Roles(ScenarioHost.RoleWithoutConnectionsVariable) },
            Cancel).ConfigureAwait(false);
    }

    [Then("the start is refused with {int} saying {string}")]
    public void ThenTheStartIsRefused(int status, string words)
    {
        var answer = graph.Start ?? throw new InvalidOperationException("The scenario reads the start's answer before it started a run.");
        answer.Status.ShouldBe(status, $"The start's answer: {answer.Body}");
        answer.Body.ShouldContain(words, Case.Sensitive, $"The start's answer: {answer.Body}");
    }
}

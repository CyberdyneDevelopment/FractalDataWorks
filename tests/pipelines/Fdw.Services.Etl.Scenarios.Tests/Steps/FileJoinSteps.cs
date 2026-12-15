using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>
/// The steps of FDW-8053's host proofs: two files of one file data store are joined on a key pair that differs only in case, by a data set a pipeline
/// reads or by a pipeline's merge join, on the ETL host under each value of the server setting.
/// </summary>
[Binding]
internal sealed class FileJoinSteps(ScenarioState state, FileJoinState files)
{
    private const string Source = "read";
    private const string Join = "join";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Given("a file data store over the file join fixture, with the containers JoinOrders and JoinRegions")]
    public async Task GivenAFileStore()
    {
        var name = "scn-files-" + state.Suffix;
        _ = await state.ExpectAsync(HttpMethod.Post, "/datastores", FileJoinBodies.Store(name), [201], Cancel).ConfigureAwait(false);
        files.DataStore = name;
    }

    [Given("a data set that joins each order to the region whose code is the order's region")]
    public async Task GivenAJoinedDataSet()
    {
        var name = "scn-filejoin-" + state.Suffix;
        var store = files.DataStore ?? throw new InvalidOperationException("The scenario makes its data set before its data store.");
        _ = await state.ExpectAsync(HttpMethod.Post, "/datasets", FileJoinBodies.DataSet(name, store), [201], Cancel).ConfigureAwait(false);
        files.DataSet = name;
    }

    // What the server stated is kept first, so the hook puts it back. The hosts cache the setting's row and learn of a change by polling, so the
    // step waits as long as FDW_SCENARIO_SETTLE_SECONDS states before the run.
    [Given("the server states {string} for InMemoryJoinIgnoresCase")]
    public async Task GivenTheSetting(string value)
    {
        files.SettingBefore = await FileJoinCalls.StatedSetting(state, Cancel).ConfigureAwait(false);
        files.SettingChanged = true;
        _ = await FileJoinCalls.State(state, value, Cancel).ConfigureAwait(false);
        (await FileJoinCalls.StatedSetting(state, Cancel).ConfigureAwait(false)).ShouldBe(value);
        await Task.Delay(ScenarioHost.Seconds(ScenarioHost.SettleVariable), Cancel).ConfigureAwait(false);
    }

    [When("a pipeline reads the data set")]
    public async Task WhenAPipelineReadsIt()
    {
        var name = "scn-filejoin-" + state.Suffix;
        var dataSet = files.DataSet ?? throw new InvalidOperationException("The scenario runs its pipeline before it made its data set.");
        _ = await state.ExpectAsync(HttpMethod.Post, "/pipelines/graph", FileJoinBodies.Pipeline(name, await HostCalls.OrganizationId(state, Cancel).ConfigureAwait(false), Source, dataSet), [201], Cancel).ConfigureAwait(false);

        // Kept before the run, so the shared hook removes the pipeline even when the run fails.
        state.Pipeline = new Subject("Pipeline", name, Guid.Empty);
        state.Run = await HostCalls.RunToItsEnd(state, name, Cancel).ConfigureAwait(false);
    }

    [When("a pipeline merge-joins each order to the region whose code is the order's region")]
    public async Task WhenAPipelineMergeJoins()
    {
        var name = "scn-mergejoin-" + state.Suffix;
        var store = files.DataStore ?? throw new InvalidOperationException("The scenario runs its pipeline before it made its data store.");
        var organization = await HostCalls.OrganizationId(state, Cancel).ConfigureAwait(false);
        _ = await state.ExpectAsync(HttpMethod.Post, "/pipelines/graph", FileJoinBodies.MergeJoinPipeline(name, organization, Join, store), [201], Cancel).ConfigureAwait(false);

        // Kept before the run, so the shared hook removes the pipeline even when the run fails.
        state.Pipeline = new Subject("Pipeline", name, Guid.Empty);
        state.Run = await HostCalls.RunToItsEnd(state, name, Cancel).ConfigureAwait(false);
    }

    [Then("the data set is a {string} data set")]
    public async Task ThenTheKindIs(string kind)
    {
        var dataSet = files.DataSet ?? throw new InvalidOperationException("The scenario reads its data set before it made one.");
        (await FileJoinCalls.Implementation(state, dataSet, Cancel).ConfigureAwait(false)).ShouldBe(kind);
    }

    [Then("the source {string} passed on {int} rows")]
    [Then("the component {string} passed on {int} rows")]
    public async Task ThenTheSourcePassedOn(string component, int rows)
    {
        var run = state.Run.ShouldNotBeNull();
        (await FileJoinCalls.RowsPassedOn(state, run.ExecutionId, component, Cancel).ConfigureAwait(false)).ShouldBe(rows);
    }
}

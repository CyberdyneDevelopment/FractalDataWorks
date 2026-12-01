using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>
/// The step of FDW-8247's host proof: a data set whose one source states its data store and no connection. The rest of the scenario is the file
/// join's (FDW-8053): its data store, its pipeline, its run and its counts; FileJoinHooks removes the data set and the store afterwards.
/// </summary>
[Binding]
internal sealed class StoreOnlySourceSteps(ScenarioState state, FileJoinState files)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Given("a data set over JoinOrders whose one source states its data store and no connection")]
    public async Task GivenAStoreOnlyDataSet()
    {
        var name = "scn-storeonly-" + state.Suffix;
        var store = files.DataStore ?? throw new InvalidOperationException("The scenario makes its data set before its data store.");
        _ = await state.ExpectAsync(HttpMethod.Post, "/datasets", StoreOnlySourceBodies.DataSet(name, store), [201], Cancel).ConfigureAwait(false);
        files.DataSet = name;
    }
}

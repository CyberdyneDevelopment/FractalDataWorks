using System;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>Steps of the scenarios of a host whose own store cannot be reached (FDW-8826).</summary>
[Binding]
internal sealed class UnreachableStoreSteps(ScenarioState state, UnreachableStoreState store)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Given("a person who may read pipelines")]
    public static void PersonReadingPipelines() => _ = ScenarioHost.Required(ScenarioHost.TokenVariable);

    [When("the person reads the run history of a pipeline on the host that cannot sign in to its store")]
    public async Task ReadHistory() =>
        store.Last = await state.SendAsync(
            HttpMethod.Get, $"/etl/pipelines/{Uri.EscapeDataString(ScenarioHost.Required(ScenarioHost.PipelineVariable))}/history", null, Cancel,
            addressVariable: ScenarioHost.EtlAddressNoSignInVariable).ConfigureAwait(false);

    [When("the person asks the live ETL host for its health")]
    public async Task AskLiveHost() => store.Last = await Health(ScenarioHost.EtlAddressVariable).ConfigureAwait(false);

    [When("the person asks the ETL host that was started with its store unreachable for its health")]
    public async Task AskHostStartedWithoutItsStore()
    {
        try
        {
            store.Last = await Health(ScenarioHost.EtlAddressStoreDownVariable).ConfigureAwait(false);
        }
        catch (HttpRequestException refused) when (refused.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionRefused })
        {
            store.Refused = true;
        }
    }

    [Then("no host answers because nothing listens at its address")]
    public void NothingListens()
    {
        store.Refused.ShouldBeTrue();
        store.Last.ShouldBeNull();
    }

    // The host's health route, as the slot tool asks it: no sign-in, no prefix.
    private static async Task<Answer> Health(string addressVariable)
    {
        using var client = new HttpClient();
        using var response = await client.GetAsync(new Uri(new Uri(ScenarioHost.Required(addressVariable)), "/health"), Cancel).ConfigureAwait(false);
        return new Answer((int)response.StatusCode, await response.Content.ReadAsStringAsync(Cancel).ConfigureAwait(false));
    }

    [Then("the store answer status is {int}")]
    public void StatusIs(int status) => store.Answered.Status.ShouldBe(status, store.Answered.Body);

    [Then("the store answer carries the code {string}")]
    public void CarriesCode(string code) => store.Answered.Body.ShouldContain(code, Case.Sensitive, store.Answered.Body);

    [Then("the store answer carries no code {string}")]
    public void CarriesNoCode(string code) => store.Answered.Body.ShouldNotContain(code, Case.Sensitive, store.Answered.Body);

    // The answer is a sentence and a code: nothing the host was given to sign in with comes back in it.
    [Then("the store answer carries no connection string")]
    public void CarriesNoConnectionString()
    {
        store.Answered.Body.ShouldNotContain("Password", Case.Insensitive, store.Answered.Body);
        store.Answered.Body.ShouldNotContain("User Id", Case.Insensitive, store.Answered.Body);
        store.Answered.Body.ShouldNotContain("Data Source", Case.Insensitive, store.Answered.Body);
    }
}

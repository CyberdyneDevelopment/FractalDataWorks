using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;
using Reqnroll.Infrastructure;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>Steps of the cost scenarios (FDW-8840): the pipelines are added on the ETL host, the list is timed on the ETL host and on the API host that forwards to it.</summary>
[Binding]
internal sealed class TemplateListCostSteps(ScenarioState state, TemplateListCostState cost, IReqnrollOutputHelper output)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private Task<Answer> SendToEtl(HttpMethod method, string route, object? body) =>
        state.SendAsync(method, route, body, Cancel, addressVariable: ScenarioHost.EtlAddressVariable);

    [Given("the host holds at least {int} pipelines")]
    public async Task HostHolds(int pipelines)
    {
        var missing = pipelines - await Count().ConfigureAwait(false);
        var allowed = int.Parse(ScenarioHost.Required(ScenarioHost.CostMaxAddedVariable), NumberStyles.None, CultureInfo.InvariantCulture);
        if (missing > allowed)
        {
            throw new InvalidOperationException($"The host needs {missing} more pipelines to hold {pipelines}, and {ScenarioHost.CostMaxAddedVariable} allows {allowed}.");
        }

        var organization = await HostCalls.OrganizationId(state, Cancel).ConfigureAwait(false);
        for (var made = 0; made < missing; made++)
        {
            var name = $"scn-cost-{state.Suffix}-{made}";
            cost.Filler.Add(name);
            await Create(AbstractPipelineBodies.Graph(name, organization, [AbstractPipelineBodies.Source()], [])).ConfigureAwait(false);
        }
    }

    [Given("a template saved last")]
    public async Task TemplateSavedLast()
    {
        cost.Template = $"scn-cost-template-{state.Suffix}";
        await Create(TemplateListBodies.Template(cost.Template, await HostCalls.OrganizationId(state, Cancel).ConfigureAwait(false))).ConfigureAwait(false);
    }

    [When("the person lists the templates {int} times through the {string} host")]
    public async Task Lists(int times, string host)
    {
        var millis = new List<double>();
        for (var call = 0; call < times; call++)
        {
            var watch = Stopwatch.StartNew();
            var answer = await state.SendAsync(HttpMethod.Get, "/pipelines/templates", null, Cancel, addressVariable: Address(host)).ConfigureAwait(false);
            watch.Stop();
            answer.Status.ShouldBe(200, answer.Body);
            millis.Add(watch.Elapsed.TotalMilliseconds);
        }

        // The first call is the cold one; the others give the spread.
        var rest = millis.Skip(1).Order().ToList();
        var pipelines = await Count().ConfigureAwait(false);
        var templates = (await ListedNames(host).ConfigureAwait(false)).Count;
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"FDW-8840 route={host} pipelines={pipelines} templates={templates} first={millis[0]:F0}ms min={rest[0]:F0}ms median={rest[rest.Count / 2]:F0}ms max={rest[^1]:F0}ms"));
    }

    [Then("the template saved last is listed through the {string} host")]
    public async Task Listed(string host) => (await ListedNames(host).ConfigureAwait(false)).ShouldContain(cost.Last);

    private static string Address(string host) => host switch
    {
        "ETL" => ScenarioHost.EtlAddressVariable,
        "API" => ScenarioHost.AddressVariable,
        _ => throw new InvalidOperationException($"The scenario names the host '{host}'; the hosts it knows are ETL and API."),
    };

    private async Task Create(object body)
    {
        var made = await SendToEtl(HttpMethod.Post, "/pipelines/graph", body).ConfigureAwait(false);
        made.Status.ShouldBe(201, made.Body);
    }

    // The number of pipelines the host holds, as the pipeline list counts them.
    private async Task<int> Count()
    {
        var answer = await SendToEtl(HttpMethod.Get, "/pipelines?total=true&take=1", null).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var page = answer.Json();
        return page.RootElement.GetProperty("total").GetInt32();
    }

    // Every template the route lists, followed page by page, so a host with more templates than a page is read to its end.
    private async Task<List<string>> ListedNames(string host)
    {
        var names = new List<string>();
        while (true)
        {
            var answer = await state.SendAsync(HttpMethod.Get, $"/pipelines/templates?skip={names.Count}", null, Cancel, addressVariable: Address(host)).ConfigureAwait(false);
            answer.Status.ShouldBe(200, answer.Body);
            using var page = answer.Json();
            var items = page.RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("name").GetString()!).ToList();
            names.AddRange(items);
            if (items.Count == 0 || !page.RootElement.GetProperty("hasMore").GetBoolean())
            {
                return names;
            }
        }
    }
}

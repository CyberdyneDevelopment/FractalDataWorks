using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>Steps of TheConnectionOfThePlatformsRows.feature (FDW-10819).</summary>
[Binding]
internal sealed class PlatformConnectionSteps
{
    private readonly ScenarioState _state;
    private string? _made;

    public PlatformConnectionSteps(ScenarioState state)
    {
        _state = state;
    }

    [When("^" + PurposedConnectionSteps.Persons + " asks for an own data store on the connection (\\w+)$")]
    public async Task Make(string person, string connection)
    {
        _made = AbstractDataStoreCalls.NewName();
        _state.Last = await PurposedConnectionCalls.Make(_state, PurposedConnectionSteps.Person(person), _made, connection, CancellationToken.None).ConfigureAwait(false);
    }

    [When("^" + PurposedConnectionSteps.Persons + " previews (\\w+) of the path (\\w+) of the data store (\\w+)$")]
    public async Task Preview(string person, string container, string path, string store) =>
        _state.Last = await _state.SendAsAsync(
            PurposedConnectionSteps.Person(person), HttpMethod.Post, "/api/v1/schema/preview",
            JsonSerializer.Serialize(new { dataStoreName = store, pathName = path, containerName = container, maxRows = 1 }), CancellationToken.None).ConfigureAwait(false);

    [When("^the tenant administrator lists the (executions|messages) of the platform$")]
    public async Task List(string rows) =>
        _state.Last = await _state.SendAsAsync(Permission.TenantAdministrator, HttpMethod.Get, $"/api/v1{Route(rows)}", null, CancellationToken.None).ConfigureAwait(false);

    [Then("the answer is a list")]
    public void IsList()
    {
        using var answer = _state.Answered.Json();
        answer.RootElement.TryGetProperty("items", out var items).ShouldBeTrue(_state.Answered.Body);
        items.ValueKind.ShouldBe(JsonValueKind.Array, _state.Answered.Body);
    }

    [AfterScenario("@FDW-10819")]
    public async Task RemoveWhatTheScenarioMade()
    {
        if (_made is { } store)
        {
            var answer = await PurposedConnectionCalls.Remove(_state, store, CancellationToken.None).ConfigureAwait(false);
            answer.Status.ShouldBeOneOf([200, 204, 404], answer.Body);
        }
    }

    private static string Route(string rows) => rows switch
    {
        "executions" => "/etl/executions?page=1&pageSize=25",
        "messages" => "/messages",
        _ => throw new ArgumentOutOfRangeException(nameof(rows), rows, "The scenario lists rows these steps do not know."),
    };
}

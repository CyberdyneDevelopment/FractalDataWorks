using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The steps of a domain query that filters on a description (FDW-8148), on the roles' query route.</summary>
[Binding]
internal sealed class DomainQueryDescriptionSteps
{
    private const string RolesQueryRoute = "/api/v1/roles/query";

    private readonly ScenarioState _state;
    private readonly DomainListState _lists;
    private readonly DescriptionSearchState _words;

    public DomainQueryDescriptionSteps(ScenarioState state, DomainListState lists, DescriptionSearchState words)
    {
        _state = state;
        _lists = lists;
        _words = words;
    }

    [When("the person queries the roles whose description contains {string}")]
    public Task Contains(string text) => Query(Permission.Lists, Description("Contains", text));

    [When("the person queries the roles whose description starts with {string}")]
    public Task StartsWith(string text) => Query(Permission.Lists, Description("StartsWith", text));

    [When("the person queries the roles whose description equals {string}")]
    public Task EqualTo(string text) => Query(Permission.Lists, Description("Equal", text));

    [When("the person queries the roles whose description ends with {string}")]
    public Task EndsWith(string text) => Query(Permission.Lists, Description("EndsWith", text));

    [When("a person of another tenant queries the roles whose description contains {string}")]
    public Task OtherTenant(string text) => Query(Permission.OtherTenantLists, Description("Contains", text));

    [When("the person queries the roles whose name is the name of {string} or whose description contains {string}")]
    public Task NameOrDescription(string alias, string text) => Query(Permission.Lists, new
    {
        logic = "Or",
        nodes = new object[]
        {
            new { field = "name", @operator = "Equal", value = _lists.Thing(alias).Name },
            Description("Contains", text),
        },
    });

    [When("the person queries the roles sorted by description")]
    public async Task SortedByDescription()
    {
        _lists.Searched = DomainList.Of("roles");
        var body = JsonSerializer.Serialize(new { sort = new[] { new { field = "description", direction = "Ascending" } } });
        _state.Last = await _state.SendAsAsync(Permission.Lists, HttpMethod.Post, RolesQueryRoute, body, CancellationToken.None).ConfigureAwait(false);
    }

    [Then("the domain list answers {string} and {string} and a total of {int}")]
    public void AnswersBoth(string first, string second, int total)
    {
        _state.Answered.Status.ShouldBe(200, _state.Answered.Body);
        using var json = _state.Answered.Json();
        json.RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("name").GetString()).Order(StringComparer.Ordinal)
            .ShouldBe(new[] { _lists.Thing(first).Name, _lists.Thing(second).Name }.Order(StringComparer.Ordinal), _state.Answered.Body);
        json.RootElement.GetProperty("total").GetInt32().ShouldBe(total, _state.Answered.Body);
    }

    private object Description(string operatorName, string text) => new { field = "description", @operator = operatorName, value = _words.Expand(text) };

    // The things a scenario made are the only ones whose descriptions hold its words, so the total counts them alone.
    private async Task Query(Permission person, object filter)
    {
        _lists.Searched = DomainList.Of("roles");
        var body = JsonSerializer.Serialize(new { filter, includeTotal = true });
        _state.Last = await _state.SendAsAsync(person, HttpMethod.Post, RolesQueryRoute, body, CancellationToken.None).ConfigureAwait(false);
    }
}

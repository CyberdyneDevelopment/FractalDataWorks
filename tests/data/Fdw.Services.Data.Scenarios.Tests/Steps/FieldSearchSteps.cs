using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The steps of the catalog's ranked search of data set fields and container fields (FDW-8149).</summary>
[Binding]
internal sealed class FieldSearchSteps
{
    private const string Route = $"{ListSearchCalls.Routes}/catalog/search";
    private const int Window = 50;

    private readonly ScenarioState _state;
    private readonly DescriptionSearchState _search;
    private readonly ListSearchState _lists;

    public FieldSearchSteps(ScenarioState state, DescriptionSearchState search, ListSearchState lists)
    {
        _state = state;
        _search = search;
        _lists = lists;
    }

    [Given("a data store {string} holding a field named {string} described as {string}")]
    public async Task NamedField(string alias, string fieldName, string description)
    {
        var name = $"ScenarioList{Guid.NewGuid():N}"[..28];
        _lists.Stores.Add(name);
        await ListSearchCalls.CreateStore(
            _state, name, null, null, [ListSearchCalls.NamedField($"{name}C", _search.Expand(fieldName), _search.Expand(description))], CancellationToken.None)
            .ConfigureAwait(false);
        _lists.Things[alias] = new ListSearchThing(name, null, null, name, ScenarioHost.Required(ScenarioHost.PathVariable));
    }

    [When("the person searches the catalog's data set fields for {string}")]
    public Task SearchDataSetFields(string text) => Ask(Permission.Write, "DataSetField", text, Window);

    [When("the person searches the catalog's container fields for {string}")]
    public Task SearchContainerFields(string text) => Ask(Permission.Write, "ContainerField", text, Window);

    [When("the person searches the catalog's container fields for {string} taking {int}")]
    public Task SearchContainerFieldsTaking(string text, int take) => Ask(Permission.Write, "ContainerField", text, take);

    [When("a person of another tenant searches the catalog's container fields for {string}")]
    public Task SearchContainerFieldsAsOtherTenant(string text) => Ask(Permission.OtherTenant, "ContainerField", text, Window);

    [When("a person of another tenant searches the catalog's data set fields for {string}")]
    public Task SearchDataSetFieldsAsOtherTenant(string text) => Ask(Permission.OtherTenant, "DataSetField", text, Window);

    [Then("the catalog answers the field {string} with the description {string}")]
    public void AnswersField(string name, string description)
    {
        using var json = Found();
        var item = Items(json).ShouldHaveSingleItem(_state.Answered.Body);
        item.GetProperty("name").GetString().ShouldBe(_search.Expand(name), _state.Answered.Body);
        item.GetProperty("description").GetString().ShouldBe(_search.Expand(description), _state.Answered.Body);
    }

    [Then("the catalog answers the fields in this order:")]
    public void AnswersInOrder(DataTable fields)
    {
        using var json = Found();
        Items(json).Select(item => item.GetProperty("name").GetString())
            .ShouldBe([.. fields.Rows.Select(row => _search.Expand(row["name"]))], _state.Answered.Body);
    }

    [Then("the catalog total is {int}")]
    public void Total(int total)
    {
        using var json = Found();
        json.RootElement.GetProperty("total").GetInt32().ShouldBe(total, _state.Answered.Body);
    }

    [Then("the catalog answers no field")]
    public void None()
    {
        using var json = Found();
        Items(json).ShouldBeEmpty(_state.Answered.Body);
        json.RootElement.GetProperty("total").GetInt32().ShouldBe(0, _state.Answered.Body);
    }

    private async Task Ask(Permission person, string kind, string text, int take) =>
        _state.Last = await ListSearchCalls.Get(
            _state, person,
            string.Create(CultureInfo.InvariantCulture, $"{Route}?q={Uri.EscapeDataString(_search.Expand(text))}&entityTypes={kind}&take={take}"),
            CancellationToken.None).ConfigureAwait(false);

    private JsonDocument Found()
    {
        _state.Answered.Status.ShouldBe(200, _state.Answered.Body);
        return _state.Answered.Json();
    }

    private static JsonElement[] Items(JsonDocument json) => [.. json.RootElement.GetProperty("items").EnumerateArray()];
}

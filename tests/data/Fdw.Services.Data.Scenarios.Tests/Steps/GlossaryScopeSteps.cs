using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>
/// The steps of GlossaryTermCategoryScope.feature (FDW-9615). The glossary person, of the scenarios' own tenant, makes that tenant's Glossary
/// category; the global glossary person, who acts in the global tenant, makes a shared one and files new terms; the other-tenant person reads the
/// glossary list. Every term and category the scenario made is removed after it, terms first, because a category with a term under it is not deleted.
/// </summary>
[Binding]
internal sealed class GlossaryScopeSteps
{
    private const string Routes = "/api/v1";

    private readonly ScenarioState _state;
    private readonly List<(Permission Maker, string Name)> _categories = [];
    private readonly List<Guid> _terms = [];
    private string? _tenantCategory;
    private string? _sharedCategory;
    private string? _refusedTerm;
    private string? _filedTerm;

    public GlossaryScopeSteps(ScenarioState state)
    {
        _state = state;
    }

    [Given("a Glossary category of the scenarios' tenant")]
    public async Task TenantCategory() => _tenantCategory = await Category(Permission.Glossary).ConfigureAwait(false);

    [Given("a shared Glossary category")]
    public async Task SharedCategory() => _sharedCategory = await Category(Permission.GlossaryGlobal).ConfigureAwait(false);

    [When("a person of the global tenant files a new term under the scenarios' tenant's category")]
    public async Task FileUnderTenantCategory() =>
        _refusedTerm = await File(_tenantCategory ?? throw new InvalidOperationException("The scenario files a term before it makes the tenant's category."))
            .ConfigureAwait(false);

    [When("a person of the global tenant files a new term under the shared category")]
    public async Task FileUnderSharedCategory() =>
        _filedTerm = await File(_sharedCategory ?? throw new InvalidOperationException("The scenario files a term before it makes the shared category."))
            .ConfigureAwait(false);

    [When("a person of another tenant reads the glossary list for the refused term")]
    public Task ReadRefused() => Read(_refusedTerm ?? throw new InvalidOperationException("The scenario reads the refused term before it files it."));

    [When("a person of another tenant reads the glossary list for the filed term")]
    public Task ReadFiled() => Read(_filedTerm ?? throw new InvalidOperationException("The scenario reads the filed term before it files it."));

    [Then("the list holds no term")]
    public void HoldsNoTerm()
    {
        using var json = _state.Answered.Json();
        json.RootElement.GetProperty("items").EnumerateArray().ToList().ShouldBeEmpty(_state.Answered.Body);
    }

    [Then("the list holds the filed term under the shared category")]
    public void HoldsFiledTerm()
    {
        using var json = _state.Answered.Json();
        var term = json.RootElement.GetProperty("items").EnumerateArray().ToList().ShouldHaveSingleItem(_state.Answered.Body);
        term.GetProperty("name").GetString().ShouldBe(_filedTerm, _state.Answered.Body);
        term.GetProperty("category").GetString().ShouldBe(_sharedCategory, _state.Answered.Body);
    }

    [AfterScenario]
    public async Task RemoveWhatIsLeft()
    {
        var failures = new List<Exception>();
        foreach (var id in _terms)
            await Remove(failures, Permission.GlossaryGlobal, $"{Routes}/catalog/glossary/{id}").ConfigureAwait(false);
        foreach (var (maker, name) in Enumerable.Reverse(_categories))
            await Remove(failures, maker, $"{Routes}/categories/{name}").ConfigureAwait(false);

        if (failures.Count > 0)
            throw new AggregateException("The glossary scope scenario could not remove every term and category it made.", failures);
    }

    private async Task<string> Category(Permission maker)
    {
        var name = $"scn-gloss-{Guid.NewGuid():N}"[..26];
        var made = await _state.SendAsAsync(
                maker, HttpMethod.Post, $"{Routes}/categories",
                JsonSerializer.Serialize(new { name, displayName = name, type = "Glossary" }), CancellationToken.None)
            .ConfigureAwait(false);
        made.Status.ShouldBe(201, made.Body);
        _categories.Add((maker, name));
        return name;
    }

    // A term the host saves is kept for removal whatever the scenario expected, so a host that wrongly accepts the refused term is left clean too.
    private async Task<string> File(string category)
    {
        var name = $"ScenarioGlossScope{Guid.NewGuid():N}"[..34];
        var answer = await _state.SendAsAsync(
                Permission.GlossaryGlobal, HttpMethod.Post, $"{Routes}/catalog/glossary",
                JsonSerializer.Serialize(new { name, definition = "A term the glossary scope scenario files.", category }), CancellationToken.None)
            .ConfigureAwait(false);
        _state.Last = answer;
        if (answer.Status == 201)
        {
            using var json = answer.Json();
            _terms.Add(json.RootElement.GetProperty("id").GetGuid());
        }

        return name;
    }

    private async Task Read(string term) =>
        _state.Last = await _state.SendAsAsync(
                Permission.OtherTenant, HttpMethod.Get, $"{Routes}/catalog/glossary?q={Uri.EscapeDataString(term)}&take=5", null, CancellationToken.None)
            .ConfigureAwait(false);

    private async Task Remove(List<Exception> failures, Permission person, string route)
    {
        try
        {
            var answer = await _state.SendAsAsync(person, HttpMethod.Delete, route, null, CancellationToken.None).ConfigureAwait(false);
            answer.Status.ShouldBeOneOf([200, 204], answer.Body);
        }
        catch (Exception exception)
        {
            failures.Add(exception);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>
/// The steps of FDW-8232's host proof: a server setting and the default theme are written only by a person acting in the global tenant
/// (FDW_SCENARIO_TOKEN_SETTINGS), and a named tenant's administrator (FDW_SCENARIO_TOKEN_TENANT_ADMIN) is refused with a code.
/// </summary>
[Binding]
internal sealed class ServerWideWriteSteps(ScenarioState state, ServerWideWriteState writes)
{
    private const string Global = ScenarioHost.SettingsTokenVariable;
    private const string TenantAdmin = ScenarioHost.TenantAdminTokenVariable;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [When("a named tenant's administrator creates the server setting {string}")]
    public async Task WhenATenantCreatesASetting(string name) =>
        writes.Answered = await state.SendAsync(
            HttpMethod.Post, "/settings/server", new { settingName = name, settingValue = "probe", dataType = "String" }, Cancel, TenantAdmin).ConfigureAwait(false);

    [When("a named tenant's administrator sets the server setting {string} to {string}")]
    public async Task WhenATenantSetsASetting(string name, string value) =>
        writes.Answered = await state.SendAsync(HttpMethod.Patch, "/settings/server/" + name, new { settingValue = value }, Cancel, TenantAdmin).ConfigureAwait(false);

    [When("the global tenant sets the server setting {string} to {string}")]
    public async Task WhenTheGlobalTenantSetsASetting(string name, string value)
    {
        writes.SettingBefore = await StatedSetting(name, Global).ConfigureAwait(false);
        writes.SettingChanged = name;
        _ = await state.ExpectAsync(HttpMethod.Patch, "/settings/server/" + name, new { settingValue = value }, [200], Cancel, Global).ConfigureAwait(false);
    }

    [When("a named tenant's administrator makes another theme the default")]
    public async Task WhenATenantMovesTheDefault()
    {
        writes.DefaultThemeBefore = await DefaultTheme(Global).ConfigureAwait(false);
        var other = await AnotherTheme(writes.DefaultThemeBefore).ConfigureAwait(false);
        writes.Answered = await state.SendAsync(HttpMethod.Post, $"/themes/{other}/default", new { }, Cancel, TenantAdmin).ConfigureAwait(false);
    }

    [When("a named tenant's administrator rewrites the default theme")]
    public async Task WhenATenantRewritesTheDefault()
    {
        var current = await DefaultTheme(Global).ConfigureAwait(false);
        writes.Answered = await state.SendAsync(HttpMethod.Patch, "/themes/" + current, new { displayName = current }, Cancel, TenantAdmin).ConfigureAwait(false);
    }

    [When("the global tenant creates a theme with the default theme's name")]
    public async Task WhenTheGlobalTenantCreatesATakenName()
    {
        var taken = await DefaultTheme(Global).ConfigureAwait(false);
        writes.Answered = await state.SendAsync(HttpMethod.Post, "/themes", new { name = taken, displayName = taken }, Cancel, Global).ConfigureAwait(false);
    }

    [When("the global tenant makes another theme the default")]
    public async Task WhenTheGlobalTenantMovesTheDefault()
    {
        writes.DefaultThemeBefore = await DefaultTheme(Global).ConfigureAwait(false);
        writes.ThemeMadeDefault = await AnotherTheme(writes.DefaultThemeBefore).ConfigureAwait(false);
        _ = await state.ExpectAsync(HttpMethod.Post, $"/themes/{writes.ThemeMadeDefault}/default", new { }, [200, 204], Cancel, Global).ConfigureAwait(false);
    }

    // The refusal answers its code in the body; a SQL error from the database's predicate would be a 500 with no such code.
    [Then("the answer is {int} with the code {string}")]
    public void ThenTheAnswerIs(int status, string code)
    {
        var answer = writes.Answered.ShouldNotBeNull();
        answer.Status.ShouldBe(status, answer.Body);
        answer.Body.ShouldContain(code);
    }

    [Then("the global tenant reads no server setting {string}")]
    public async Task ThenNoSettingIsStored(string name) => (await StatedSetting(name, Global).ConfigureAwait(false)).ShouldBeNull();

    [Then("a named tenant's administrator reads {string} for the server setting {string}")]
    public async Task ThenATenantReads(string value, string name) => (await StatedSetting(name, TenantAdmin).ConfigureAwait(false)).ShouldBe(value);

    [Then("the default theme is the one it was")]
    public async Task ThenTheDefaultIsUnchanged() => (await DefaultTheme(Global).ConfigureAwait(false)).ShouldBe(writes.DefaultThemeBefore);

    [Then("a named tenant's administrator reads that theme as the default")]
    public async Task ThenATenantReadsTheDefault() => (await DefaultTheme(TenantAdmin).ConfigureAwait(false)).ShouldBe(writes.ThemeMadeDefault);

    // What the server states for a setting, or null when it states none (404, or a declared setting with no value).
    internal async Task<string?> StatedSetting(string name, string tokenVariable)
    {
        var answer = await state.ExpectAsync(HttpMethod.Get, "/settings/server/" + name, null, [200, 404], Cancel, tokenVariable).ConfigureAwait(false);
        if (answer.Status == 404)
            return null;

        using var json = answer.Json();
        var value = json.RootElement.GetProperty("settingValue").GetString();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    internal async Task<string> DefaultTheme(string tokenVariable)
    {
        var answer = await state.ExpectAsync(HttpMethod.Get, "/themes/default", null, [200], Cancel, tokenVariable).ConfigureAwait(false);
        using var json = answer.Json();
        return json.RootElement.GetProperty("name").GetString().ShouldNotBeNull();
    }

    // The name of the theme a scenario makes when the server holds one only. Fixed, so a run that is stopped before its hook runs leaves one known theme, which the
    // next run finds as "another" and does not make again.
    private const string SecondThemeName = "ScenarioSecondTheme";

    // A theme that is not the default, by name order, so the same one is chosen every run. A freshly built server holds the seeded theme only, so the scenario
    // makes its own second one (a POST /themes from the global tenant) and says so in the state; its hook takes that one away. A server that already holds another
    // is not touched, so nothing the scenario did not make is ever removed.
    private async Task<string> AnotherTheme(string current)
    {
        var existing = await OtherThemes(current).ConfigureAwait(false);
        if (existing.Count > 0)
            return existing[0];

        _ = await state.ExpectAsync(
            HttpMethod.Post, "/themes", new { name = SecondThemeName, displayName = SecondThemeName }, [201], Cancel, Global).ConfigureAwait(false);
        writes.ThemeCreated = SecondThemeName;
        return SecondThemeName;
    }

    private async Task<List<string>> OtherThemes(string current)
    {
        var answer = await state.ExpectAsync(HttpMethod.Get, "/themes", null, [200], Cancel, Global).ConfigureAwait(false);
        using var json = answer.Json();
        var list = json.RootElement.ValueKind == JsonValueKind.Array
            ? json.RootElement
            : json.RootElement.EnumerateObject().First(property => property.Value.ValueKind == JsonValueKind.Array).Value;
        var names = new List<string>();
        foreach (var theme in list.EnumerateArray())
            names.Add(theme.GetProperty("name").GetString().ShouldNotBeNull());
        return [.. names.Where(name => !string.Equals(name, current, StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
    }
}

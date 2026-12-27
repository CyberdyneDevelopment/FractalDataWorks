using System;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>
/// The steps of the language-put-back window (FDW-10803): on a host that states no description language, a server setting is read with a notice, the description language
/// is put back through its route, and the setting then shows its description. The teardown script and the restart leave the host as the window found it.
/// </summary>
[Binding]
internal sealed class LanguagePutBackSteps
{
    private const string Routes = "/api/v1";
    private const string LanguageRoute = $"{Routes}/settings/server/DescriptionLanguage";

    private readonly ScenarioState _state;
    private readonly DomainListState _lists;

    public LanguagePutBackSteps(ScenarioState state, DomainListState lists)
    {
        _state = state;
        _lists = lists;
    }

    [When("the person reads the fixture server setting")]
    public async Task ReadFixtureSetting() => _state.Last = await _state.SendAsAsync(
        Permission.Settings, HttpMethod.Get, $"{Routes}/settings/server/{Uri.EscapeDataString(_lists.StoredName)}", null, CancellationToken.None).ConfigureAwait(false);

    [When("the person puts the description language back")]
    public async Task PutLanguageBack()
    {
        // The write omits the value, so the stored value is kept; it only switches the required setting on again.
        _state.Last = await _state.SendAsAsync(
            Permission.Settings, HttpMethod.Patch, LanguageRoute, JsonSerializer.Serialize(new { isActive = true }), CancellationToken.None).ConfigureAwait(false);
        _state.Answered.Status.ShouldBe(200, _state.Answered.Body);

        // The hosts read a server setting through their settings cache, which drops a change at its next cache-change poll (CacheChangePoller, FDW-4782), so the description
        // language the write put back is seen only after FDW_SCENARIO_SETTLE_SECONDS: the same wait a change of the reach takes before a search is judged by it.
        var variable = ScenarioHost.Required(DescriptionSearchCalls.SettleVariable);
        if (!int.TryParse(variable, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) || seconds <= 0)
            throw new InvalidOperationException($"{DescriptionSearchCalls.SettleVariable} must be a whole number of seconds above zero, and is '{variable}'. Nothing stands in for it.");

        await Task.Delay(TimeSpan.FromSeconds(seconds), CancellationToken.None).ConfigureAwait(false);
    }

    [Then("the answer carries a notice")]
    public void CarriesNotice()
    {
        _state.Answered.Status.ShouldBe(200, _state.Answered.Body);
        using var json = _state.Answered.Json();
        json.RootElement.TryGetProperty("notice", out var notice).ShouldBeTrue(_state.Answered.Body);
        notice.GetString().ShouldNotBeNullOrEmpty();
    }

    [Then("the answer shows a description")]
    public void ShowsDescription()
    {
        _state.Answered.Status.ShouldBe(200, _state.Answered.Body);
        using var json = _state.Answered.Json();
        json.RootElement.GetProperty("description").GetString().ShouldNotBeNullOrEmpty();
    }
}

using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>Puts back what a server-wide write scenario changed from the global tenant: the setting's value and the default theme.</summary>
[Binding]
internal sealed class ServerWideWriteHooks(ScenarioState state, ServerWideWriteState writes)
{
    [AfterScenario]
    public async Task PutBackWhatTheScenarioChanged()
    {
        var left = new List<string>();

        // A server that stated nothing reads "true", the value the option declares, so that is what it is left stating.
        if (writes.SettingChanged is { } setting)
        {
            var answer = await state.SendAsync(
                HttpMethod.Patch, "/settings/server/" + setting, new { settingValue = writes.SettingBefore ?? "true" }, CancellationToken.None,
                ScenarioHost.SettingsTokenVariable).ConfigureAwait(false);
            if (answer.Status != 200)
                left.Add($"the setting {setting} was not put back: {answer.Status} {answer.Body}");
        }

        if (writes.ThemeMadeDefault is not null && writes.DefaultThemeBefore is { } before)
        {
            var answer = await state.SendAsync(
                HttpMethod.Post, $"/themes/{before}/default", new { }, CancellationToken.None, ScenarioHost.SettingsTokenVariable).ConfigureAwait(false);
            if (answer.Status is not (200 or 204))
                left.Add($"the default theme '{before}' was not put back: {answer.Status} {answer.Body}");
        }

        // After the default is back: the provider refuses to remove the default theme, and this one may have been made it.
        if (writes.ThemeCreated is { } created)
        {
            var answer = await state.SendAsync(
                HttpMethod.Delete, "/themes/" + created, null, CancellationToken.None, ScenarioHost.SettingsTokenVariable).ConfigureAwait(false);
            if (answer.Status is not (200 or 204 or 404))
                left.Add($"the theme '{created}' the scenario made was not taken away: {answer.Status} {answer.Body}");
        }

        left.ShouldBeEmpty("The scenario could not put back all it changed.");
    }
}

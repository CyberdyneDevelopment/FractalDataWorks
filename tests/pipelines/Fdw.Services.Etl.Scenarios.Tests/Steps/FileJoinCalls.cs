using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>The calls of the file join scenarios that their steps and their after-scenario hook share.</summary>
internal static class FileJoinCalls
{
    internal const string Setting = "InMemoryJoinIgnoresCase";

    private const string SettingRoute = "/settings/server/" + Setting;

    // What the server states for the setting, or null when it states none (the route answers 404, or a declared setting with no value).
    internal static async Task<string?> StatedSetting(ScenarioState state, CancellationToken cancellationToken)
    {
        var answer = await state.ExpectAsync(HttpMethod.Get, SettingRoute, null, [200, 404], cancellationToken, ScenarioHost.SettingsTokenVariable).ConfigureAwait(false);
        if (answer.Status == 404)
        {
            return null;
        }

        using var json = answer.Json();
        var value = json.RootElement.GetProperty("settingValue").GetString();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    internal static Task<Answer> State(ScenarioState state, string value, CancellationToken cancellationToken) =>
        state.ExpectAsync(HttpMethod.Patch, SettingRoute, new { settingValue = value }, [200], cancellationToken, ScenarioHost.SettingsTokenVariable);

    internal static async Task<string?> Implementation(ScenarioState state, string dataSet, CancellationToken cancellationToken)
    {
        var answer = await state.ExpectAsync(HttpMethod.Get, $"/datasets/{dataSet}", null, [200], cancellationToken).ConfigureAwait(false);
        using var json = answer.Json();
        return json.RootElement.GetProperty("implementation").GetString();
    }

    // The rows a component passed on in a run, summed over the stages that state it (a component runs in one); a run whose records hold no
    // such figure fails the step and shows the whole tracking.
    internal static async Task<long> RowsPassedOn(ScenarioState state, Guid execution, string component, CancellationToken cancellationToken)
    {
        var answer = await state.ExpectAsync(HttpMethod.Get, $"/etl/executions/{execution}/tracking", null, [200], cancellationToken).ConfigureAwait(false);
        using var tracking = answer.Json();
        var figures = tracking.RootElement.GetProperty("stages").EnumerateArray()
            .SelectMany(stage => stage.GetProperty("components").EnumerateArray())
            .Where(item => string.Equals(item.GetProperty("name").GetString(), component, StringComparison.Ordinal)
                && item.TryGetProperty("rowsOut", out var rows) && rows.ValueKind == JsonValueKind.Number)
            .Select(item => item.GetProperty("rowsOut").GetInt64())
            .ToList();
        figures.ShouldNotBeEmpty($"The run {execution} states no rows passed on by '{component}': {answer.Body}");
        return figures.Sum();
    }
}

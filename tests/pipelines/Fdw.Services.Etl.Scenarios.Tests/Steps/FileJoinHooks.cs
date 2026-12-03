using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>
/// Removes the data set and the data stores a file join scenario made and puts the setting back. It runs after the shared hook has removed the
/// pipeline that reads the data set.
/// </summary>
[Binding]
internal sealed class FileJoinHooks(ScenarioState state, FileJoinState files)
{
    [AfterScenario(Order = 20000)]
    public async Task PutBackWhatTheScenarioChanged()
    {
        var left = new List<string>();
        if (files.DataSet is { } dataSet)
        {
            await Remove($"/datasets/{dataSet}", left).ConfigureAwait(false);
        }

        if (files.DataStore is { } store)
        {
            await Remove($"/datastores/{store}", left).ConfigureAwait(false);
        }

        if (files.SecondDataStore is { } second)
        {
            await Remove($"/datastores/{second}", left).ConfigureAwait(false);
        }

        // A server that stated nothing reads "true", the value the option declares, so that is what it is left stating.
        if (files.SettingChanged)
        {
            var answer = await state.SendAsync(
                HttpMethod.Patch, "/settings/server/" + FileJoinCalls.Setting, new { settingValue = files.SettingBefore ?? "true" }, CancellationToken.None,
                ScenarioHost.SettingsTokenVariable).ConfigureAwait(false);
            if (answer.Status != 200)
            {
                left.Add($"the setting {FileJoinCalls.Setting} was not put back: {answer.Status} {answer.Body}");
            }
        }

        left.ShouldBeEmpty("The scenario could not remove or put back all it changed.");
    }

    private async Task Remove(string route, List<string> left)
    {
        var answer = await state.SendAsync(HttpMethod.Delete, route, null, CancellationToken.None).ConfigureAwait(false);
        if (answer.Status is not (200 or 204))
        {
            left.Add($"DELETE {route} answered {answer.Status}: {answer.Body}");
        }
    }
}

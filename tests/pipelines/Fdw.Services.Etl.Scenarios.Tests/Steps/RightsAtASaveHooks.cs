using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>Removes what a scenario of rights at a save made (FDW-11040): the schedule, then the pipeline it holds, then the workspace that owned it.</summary>
[Binding]
internal sealed class RightsAtASaveHooks(ScenarioState state, RightsAtASaveState made)
{
    [AfterScenario("@FDW-11040")]
    public async Task RemoveWhatTheScenarioMade()
    {
        List<string?> routes =
        [
            made.Schedule is { } schedule ? $"/schedules/{schedule}" : null,
            made.Pipeline is { } pipeline ? $"/pipelines/{pipeline}" : null,
            made.Workspace is { } workspace ? $"/workspaces/{workspace}" : null,
        ];
        foreach (var route in routes)
        {
            if (route is null) continue;

            var answer = await state.SendAsync(HttpMethod.Delete, route, null, CancellationToken.None).ConfigureAwait(false);
            answer.Status.ShouldBeOneOf([200, 204, 404], answer.Body);
        }
    }
}

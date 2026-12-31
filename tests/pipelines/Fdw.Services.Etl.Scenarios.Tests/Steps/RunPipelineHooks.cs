using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>Removes what a scenario of a refused run made: the webhook and the schedule, then the pipelines, the last made first.</summary>
[Binding]
internal sealed class RunPipelineHooks(ScenarioState state, RunPipelineState made)
{
    // Why after the common hook: an evaluation is detached from its pipeline before the pipeline is deleted.
    [AfterScenario("@FDW-11088", "@FDW-11076", Order = 20000)]
    public async Task RemoveWhatTheScenarioMade()
    {
        List<string> routes = [];
        if (made.Webhook is { } webhook) routes.Add($"/webhooks/{webhook}");
        if (made.Schedule is { } schedule) routes.Add($"/schedules/{schedule}");
        for (var index = made.Pipelines.Count - 1; index >= 0; index--)
        {
            routes.Add($"/pipelines/{made.Pipelines[index]}");
        }

        foreach (var route in routes)
        {
            var answer = await state.SendAsync(HttpMethod.Delete, route, null, CancellationToken.None).ConfigureAwait(false);
            answer.Status.ShouldBeOneOf([200, 204, 404], answer.Body);
        }
    }
}

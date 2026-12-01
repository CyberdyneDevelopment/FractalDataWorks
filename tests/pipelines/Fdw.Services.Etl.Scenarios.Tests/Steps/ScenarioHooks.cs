using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

[Binding]
internal sealed class ScenarioHooks(ScenarioState state)
{
    [BeforeScenario(Order = 0)]
    public static void SkipWhenNoHostIsStated()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ScenarioHost.AddressVariable)))
        {
            Assert.Skip($"No host is stated: set {ScenarioHost.AddressVariable} to run these scenarios.");
        }
    }

    // Removes what the scenario made, in the order the host allows: alerts closed, evaluations detached and deleted, then the policy, the schedule it is
    // scoped to and the pipeline the schedule runs.
    // What cannot be removed is said together, so the person running knows what is left on the host.
    [AfterScenario]
    public async Task RemoveWhatWasMade()
    {
        var left = new List<string>();
        foreach (var subject in state.Attachments.Select(attachment => attachment.Subject).Distinct().ToList())
        {
            foreach (var alert in await HostCalls.Alerts(state, subject, CancellationToken.None).ConfigureAwait(false))
            {
                if (!string.Equals(alert.State, "Resolved", StringComparison.Ordinal))
                {
                    await Remove(HttpMethod.Post, $"/escalation/alerts/{alert.Id}/resolve", new { }, left).ConfigureAwait(false);
                }
            }
        }

        foreach (var attachment in state.Attachments)
        {
            await Remove(HttpMethod.Delete, $"/evaluations/{attachment.Evaluation}/subjects/{attachment.Subject.Kind}/{attachment.Subject.Id}", null, left)
                .ConfigureAwait(false);
        }

        foreach (var evaluation in state.Evaluations.Values)
        {
            await Remove(HttpMethod.Delete, $"/evaluations/{evaluation}", null, left).ConfigureAwait(false);
        }

        if (state.PolicyId is { } policy)
        {
            await Remove(HttpMethod.Delete, $"/escalation/policies/{policy}", null, left).ConfigureAwait(false);
        }

        if (state.ScheduleName is { } schedule)
        {
            await Remove(HttpMethod.Delete, $"/schedules/{schedule}", null, left).ConfigureAwait(false);
        }

        if (state.Pipeline is { } pipeline)
        {
            await Remove(HttpMethod.Delete, $"/pipelines/{pipeline.Name}", null, left).ConfigureAwait(false);
        }

        left.ShouldBeEmpty("The scenario could not remove all it made.");
    }

    private async Task Remove(HttpMethod method, string route, object? body, List<string> left)
    {
        var answer = await state.SendAsync(method, route, body, CancellationToken.None).ConfigureAwait(false);
        if (answer.Status is not (200 or 204))
        {
            left.Add($"{method} {route} answered {answer.Status}: {answer.Body}");
        }
    }
}

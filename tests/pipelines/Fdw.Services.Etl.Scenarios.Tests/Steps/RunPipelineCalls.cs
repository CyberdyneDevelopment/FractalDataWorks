using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>The calls the scenarios of a refused run make of the host (FDW-11040, FDW-11088).</summary>
internal static class RunPipelineCalls
{
    internal static async Task Make(ScenarioState state, RunPipelineState made, string name, object graph, CancellationToken cancellationToken)
    {
        made.Pipelines.Add(name);
        await state.ExpectAsync(HttpMethod.Post, "/pipelines/graph", graph, [201], cancellationToken).ConfigureAwait(false);
    }

    internal static async Task Change(ScenarioState state, string name, object graph, CancellationToken cancellationToken) =>
        await state.ExpectAsync(HttpMethod.Patch, $"/pipelines/{name}/graph", graph, [200], cancellationToken).ConfigureAwait(false);

    internal static async Task WaitForState(ScenarioState state, Guid execution, string wanted, CancellationToken cancellationToken) =>
        await Until(
            async () =>
            {
                var answer = await state.ExpectAsync(HttpMethod.Get, $"/etl/executions/{execution}", null, [200, 404], cancellationToken).ConfigureAwait(false);
                if (answer.Status != 200) return false;

                using var record = answer.Json();
                return string.Equals(record.RootElement.GetProperty("state").GetString(), wanted, StringComparison.Ordinal);
            },
            $"the run {execution} was not '{wanted}'", cancellationToken).ConfigureAwait(false);

    // Waits for a run that has the result code, among the runs the route lists.
    internal static async Task WaitForARunWith(ScenarioState state, string route, string pipeline, string resultCode, CancellationToken cancellationToken) =>
        await Until(
            async () =>
            {
                var answer = await state.ExpectAsync(HttpMethod.Get, route, null, [200], cancellationToken).ConfigureAwait(false);
                using var page = answer.Json();
                return page.RootElement.GetProperty("items").EnumerateArray().Any(item =>
                    item.GetProperty("name").GetString()!.Contains(pipeline, StringComparison.Ordinal)
                    && item.TryGetProperty("resultCode", out var code) && string.Equals(code.GetString(), resultCode, StringComparison.Ordinal));
            },
            $"no run of '{pipeline}' ended with {resultCode}", cancellationToken).ConfigureAwait(false);

    internal static async Task Until(Func<Task<bool>> holds, string otherwise, CancellationToken cancellationToken)
    {
        var waited = Stopwatch.StartNew();
        while (waited.Elapsed < ScenarioHost.Seconds(ScenarioHost.WaitVariable))
        {
            if (await holds().ConfigureAwait(false)) return;

            await Task.Delay(ScenarioHost.Seconds(ScenarioHost.PollVariable), cancellationToken).ConfigureAwait(false);
        }

        throw new InvalidOperationException($"In the time {ScenarioHost.WaitVariable} states, {otherwise}.");
    }
}

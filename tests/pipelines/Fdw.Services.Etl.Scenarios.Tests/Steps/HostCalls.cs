using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>The calls a scenario makes of the host.</summary>
internal static class HostCalls
{
    // The states a run does not leave.
    private static readonly string[] Ended = ["Completed", "Failed", "Cancelled", "TimedOut", "Interrupted"];

    // The organization a new pipeline belongs to, found by the slug the run states: a seeded organization's id is made anew by each rebuild of the database,
    // its slug is not. The list is read a page at a time until the slug is found; an organization that is not there, or not active, stops the scenario.
    internal static async Task<Guid> OrganizationId(ScenarioState state, CancellationToken cancellationToken)
    {
        var slug = ScenarioHost.Required(ScenarioHost.OrganizationVariable);
        var skip = 0;
        while (true)
        {
            var answer = await state.ExpectAsync(HttpMethod.Get, $"/organizations?skip={skip}&take=100", null, [200], cancellationToken).ConfigureAwait(false);
            using var page = answer.Json();
            var items = page.RootElement.GetProperty("items").EnumerateArray().ToList();
            if (items.FirstOrDefault(item => string.Equals(item.GetProperty("slug").GetString(), slug, StringComparison.Ordinal)) is { ValueKind: JsonValueKind.Object } found)
            {
                return found.GetProperty("isActive").GetBoolean()
                    ? found.GetProperty("id").GetGuid()
                    : throw new InvalidOperationException($"The organization '{slug}' that {ScenarioHost.OrganizationVariable} states is not active.");
            }

            if (items.Count == 0 || !page.RootElement.GetProperty("hasMore").GetBoolean())
            {
                throw new InvalidOperationException($"The caller's tenant has no organization with the slug '{slug}' that {ScenarioHost.OrganizationVariable} states.");
            }

            skip += items.Count;
        }
    }

    internal static async Task<Guid> ReadPipelineId(ScenarioState state, string pipeline, CancellationToken cancellationToken)
    {
        var answer = await state.ExpectAsync(HttpMethod.Post, "/pipelines/get", new { name = pipeline }, [200], cancellationToken).ConfigureAwait(false);
        using var read = answer.Json();
        return read.RootElement.GetProperty("id").GetGuid();
    }

    // The ids by which an evaluation is attached to a component (FDW-8120).
    internal static async Task<IReadOnlyDictionary<string, Guid>> ReadComponentIds(ScenarioState state, string pipeline, CancellationToken cancellationToken)
    {
        var answer = await state.ExpectAsync(HttpMethod.Get, $"/pipelines/{pipeline}/graph", null, [200], cancellationToken).ConfigureAwait(false);
        using var graph = answer.Json();
        return graph.RootElement.GetProperty("components").EnumerateArray().ToDictionary(
            component => component.GetProperty("name").GetString()!, component => component.GetProperty("id").GetGuid(), StringComparer.Ordinal);
    }

    internal static async Task<RunRecord> RunToItsEnd(ScenarioState state, string pipeline, CancellationToken cancellationToken) =>
        await WaitForTheEnd(state, pipeline, await Start(state, pipeline, cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);

    // Starts a run of the pipeline and answers its execution, without waiting for it (FDW-9502: a sweep judges a run while it runs).
    internal static async Task<Guid> Start(ScenarioState state, string pipeline, CancellationToken cancellationToken)
    {
        var started = await state.ExpectAsync(HttpMethod.Post, "/etl/trigger/pipeline", ScenarioBodies.Run(pipeline), [200, 202], cancellationToken).ConfigureAwait(false);
        using var accepted = started.Json();
        return accepted.RootElement.GetProperty("executionId").GetGuid();
    }

    internal static async Task<RunRecord> WaitForTheEnd(ScenarioState state, string pipeline, Guid execution, CancellationToken cancellationToken)
    {
        var last = "no record yet";
        var waited = Stopwatch.StartNew();
        while (waited.Elapsed < ScenarioHost.Seconds(ScenarioHost.WaitVariable))
        {
            // Why a 404 is waited through: the run is accepted before its record can be read.
            var answer = await state.ExpectAsync(HttpMethod.Get, $"/etl/executions/{execution}", null, [200, 404], cancellationToken).ConfigureAwait(false);
            if (answer.Status == 200)
            {
                using var record = answer.Json();
                last = record.RootElement.GetProperty("state").GetString()!;
                if (Ended.Contains(last, StringComparer.Ordinal))
                {
                    return new RunRecord(execution, last, Text(record.RootElement, "resultCode"), Text(record.RootElement, "resultMessage"));
                }
            }

            await Task.Delay(ScenarioHost.Seconds(ScenarioHost.PollVariable), cancellationToken).ConfigureAwait(false);
        }

        throw new InvalidOperationException($"The run {execution} of '{pipeline}' had not ended in the time {ScenarioHost.WaitVariable} states; it was last '{last}'.");
    }

    internal static async Task<IReadOnlyList<AlertRecord>> Alerts(ScenarioState state, Subject subject, CancellationToken cancellationToken)
    {
        var route = $"/escalation/alerts?subjectKind={subject.Kind}&subjectName={Uri.EscapeDataString(subject.Name)}&take=50";
        var answer = await state.ExpectAsync(HttpMethod.Get, route, null, [200], cancellationToken).ConfigureAwait(false);
        using var page = answer.Json();
        return [.. page.RootElement.GetProperty("items").EnumerateArray().Select(item => new AlertRecord(
            item.GetProperty("id").GetGuid(), item.GetProperty("evaluationName").GetString()!, item.GetProperty("state").GetString()!,
            item.GetProperty("currentLevel").GetInt32(), item.GetProperty("message").GetString()!))];
    }

    // Waits until the subject has an alert of the evaluation that satisfies what is asked of it.
    internal static async Task<AlertRecord> WaitForAlert(
        ScenarioState state, Subject subject, string evaluation, Func<AlertRecord, bool> wanted, string asked, CancellationToken cancellationToken)
    {
        var seen = "none";
        var waited = Stopwatch.StartNew();
        while (waited.Elapsed < ScenarioHost.Seconds(ScenarioHost.WaitVariable))
        {
            var alerts = (await Alerts(state, subject, cancellationToken).ConfigureAwait(false))
                .Where(alert => string.Equals(alert.EvaluationName, evaluation, StringComparison.Ordinal)).ToList();
            if (alerts.FirstOrDefault(wanted) is { } found)
            {
                return found;
            }

            seen = alerts.Count == 0 ? "none" : JsonSerializer.Serialize(alerts);
            await Task.Delay(ScenarioHost.Seconds(ScenarioHost.PollVariable), cancellationToken).ConfigureAwait(false);
        }

        throw new InvalidOperationException(
            $"No alert of '{evaluation}' on the {subject.Kind} '{subject.Name}' was {asked} in the time {ScenarioHost.WaitVariable} states; seen: {seen}.");
    }

    private static string? Text(JsonElement record, string member) =>
        record.TryGetProperty(member, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

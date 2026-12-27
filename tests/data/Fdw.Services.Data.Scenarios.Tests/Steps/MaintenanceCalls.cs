using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The calls the maintenance scenarios make.</summary>
internal static class MaintenanceCalls
{
    private const string Routes = "/api/v1";
    private const string OrganizationVariable = "FDW_SCENARIO_ORGANIZATION";
    private const string WaitVariable = "FDW_SCENARIO_WAIT_SECONDS";
    private const string PollVariable = "FDW_SCENARIO_POLL_SECONDS";
    private const string RowsContainer = "ScenarioMaintenanceRows";
    private const string KindColumn = "RowKind";

    // The organization of the person's own tenant, by the slug the run gives. The list holds the caller's tenant only.
    internal static async Task<Guid> OrganizationId(ScenarioState state, Permission person, CancellationToken cancellationToken)
    {
        var slug = ScenarioHost.Required(OrganizationVariable);
        using var page = await Read(state, person, "/organizations?skip=0&take=100", cancellationToken).ConfigureAwait(false);
        return page.RootElement.GetProperty("items").EnumerateArray()
            .Single(item => string.Equals(item.GetProperty("slug").GetString(), slug, StringComparison.Ordinal)).GetProperty("id").GetGuid();
    }

    internal static async Task<Guid> PipelineId(ScenarioState state, Permission person, string pipeline, CancellationToken cancellationToken)
    {
        var answer = await Send(state, person, HttpMethod.Post, "/pipelines/get", new { name = pipeline }, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var read = answer.Json();
        return read.RootElement.GetProperty("id").GetGuid();
    }

    internal static Task<Answer> Send(ScenarioState state, Permission person, HttpMethod method, string route, object? body, CancellationToken cancellationToken) =>
        state.SendAsAsync(person, method, $"{Routes}{route}", body is null ? null : JsonSerializer.Serialize(body), cancellationToken);

    // The record of the schedule's fire. The scheduler names a fire after its schedule and the time it was due.
    internal static async Task<ExecutionRecord?> Fire(ScenarioState state, Permission person, string schedule, CancellationToken cancellationToken)
    {
        using var page = await Read(state, person, "/etl/executions?itemType=ScheduleFire&page=1&pageSize=100", cancellationToken).ConfigureAwait(false);
        return page.RootElement.GetProperty("items").EnumerateArray().Select(Record)
            .SingleOrDefault(record => record.Name.StartsWith($"{schedule}_", StringComparison.Ordinal));
    }

    internal static async Task<IReadOnlyList<ExecutionRecord>> Children(ScenarioState state, Permission person, Guid record, CancellationToken cancellationToken)
    {
        using var children = await Read(state, person, $"/etl/executions/{record}/children", cancellationToken).ConfigureAwait(false);
        return [.. children.RootElement.EnumerateArray().Select(Record)];
    }

    // How many rows of a kind the two maintenance tables hold, read from the table that the fixture's triggers keep equal to them.
    internal static async Task<int> Rows(ScenarioState state, string kind, CancellationToken cancellationToken)
    {
        var answer = await state.SendAsAsync(
            Permission.Read, HttpMethod.Get, $"{ScenarioState.ContainerBase(RowsContainer)}/fields/{KindColumn}/values?q={Uri.EscapeDataString(kind)}&take=50", null, cancellationToken)
            .ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var values = answer.Json();
        return values.RootElement.GetProperty("items").EnumerateArray()
            .Where(item => string.Equals(item.GetProperty("value").GetString(), kind, StringComparison.Ordinal))
            .Sum(item => item.GetProperty("rows").GetInt32());
    }

    // Asks until the answer is the wanted one or the time the run allows has passed, and gives the last answer.
    internal static async Task<T> Until<T>(Func<Task<T>> ask, Func<T, bool> wanted, CancellationToken cancellationToken)
    {
        var limit = Seconds(WaitVariable);
        var poll = Seconds(PollVariable);
        var waited = Stopwatch.StartNew();
        while (true)
        {
            var last = await ask().ConfigureAwait(false);
            if (wanted(last) || waited.Elapsed >= limit)
                return last;

            await Task.Delay(poll, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<JsonDocument> Read(ScenarioState state, Permission person, string route, CancellationToken cancellationToken)
    {
        var answer = await Send(state, person, HttpMethod.Get, route, null, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        return answer.Json();
    }

    private static ExecutionRecord Record(JsonElement item) => new(
        item.GetProperty("id").GetGuid(),
        item.GetProperty("name").GetString()!,
        item.GetProperty("state").GetString()!,
        Text(item, "triggerSource"),
        Text(item, "completedAt") is not null,
        Text(item, "resultMessage"));

    private static string? Text(JsonElement item, string member) =>
        item.TryGetProperty(member, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static TimeSpan Seconds(string variable)
    {
        var text = ScenarioHost.Required(variable);
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds > 0
            ? TimeSpan.FromSeconds(seconds)
            : throw new InvalidOperationException($"{variable} must be a whole number of seconds above zero, and is '{text}'. Nothing stands in for it.");
    }
}

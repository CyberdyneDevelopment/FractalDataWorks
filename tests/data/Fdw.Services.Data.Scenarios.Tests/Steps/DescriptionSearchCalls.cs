using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The calls the description search steps and their after-scenario hook share.</summary>
internal static class DescriptionSearchCalls
{
    private const string Routes = "/api/v1";
    private const string ReachRoute = $"{Routes}/settings/server/DescriptionSearchReach";
    internal const string SettleVariable = "FDW_SCENARIO_SETTLE_SECONDS";

    // When the reach was last written, as a Stopwatch timestamp; 0 until the run writes it. A host that answers a list for the host the reach was written on (the API
    // host forwards the pipeline, script and webhook lists to the ETL host) reads the reach through its own settings cache, which drops a change at its next
    // cache-change poll (CacheChangePoller, every CacheChangePollIntervalSeconds, FDW-4782), so a search made at once can still be judged by the old reach.
    private static long _reachWrittenAt;

    /// <summary>
    /// Waits until the hosts have had time to see the reach the run last wrote: FDW_SCENARIO_SETTLE_SECONDS (more than the hosts' CacheChangePollIntervalSeconds: the
    /// stated setting, or 10 where a host states none) after the write; no wait when the run has written none, or when the time has passed.
    /// </summary>
    internal static async Task SettledAfterReach(CancellationToken cancellationToken)
    {
        var written = Interlocked.Read(ref _reachWrittenAt);
        if (written == 0)
            return;

        var variable = ScenarioHost.Required(SettleVariable);
        if (!int.TryParse(variable, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) || seconds <= 0)
            throw new InvalidOperationException($"{SettleVariable} must be a whole number of seconds above zero, and is '{variable}'. Nothing stands in for it.");

        var wait = TimeSpan.FromSeconds(seconds) - Stopwatch.GetElapsedTime(written);
        if (wait > TimeSpan.Zero)
            await Task.Delay(wait, cancellationToken).ConfigureAwait(false);
    }

    internal static async Task Create(ScenarioState state, string name, string? description, string? fieldDescription, CancellationToken cancellationToken)
    {
        var body = new
        {
            name,
            description,
            // The create route refuses a data set with no version on hosts that carry FDW-8230's fault; "1.0" is valid either way.
            version = "1.0",
            fields = new[] { new { name = DataSetKindBodies.OrdersField, dataType = "Int32", isNullable = false, isFilterable = true, description = fieldDescription } },
            sources = new[] { DataSetKindBodies.Orders() },
        };
        var answer = await state.SendAsAsync(Permission.Write, HttpMethod.Post, $"{Routes}/datasets", JsonSerializer.Serialize(body), cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(201, answer.Body);
    }

    internal static async Task AddSample(ScenarioState state, string name, string description, CancellationToken cancellationToken)
    {
        var body = new
        {
            sampleName = "ScenarioSample",
            description,
            isDefault = false,
            rows = new[] { new Dictionary<string, string?>(StringComparer.Ordinal) { [DataSetKindBodies.OrdersField] = "1" } },
        };
        var answer = await state.SendAsAsync(Permission.Write, HttpMethod.Post, $"{Routes}/datasets/{name}/samples", JsonSerializer.Serialize(body), cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBeOneOf([200, 201], answer.Body);
    }

    internal static async Task Describe(ScenarioState state, string name, string description, CancellationToken cancellationToken)
    {
        var answer = await DataSetKindCalls.Patch(state, name, new { description }, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
    }

    internal static Task<Answer> Search(ScenarioState state, Permission person, string text, string? match, int? skip, int? take, bool total, CancellationToken cancellationToken)
    {
        var url = $"{Routes}/datasets?q={Uri.EscapeDataString(text)}";
        if (match is not null)
            url += $"&match={Uri.EscapeDataString(match)}";
        if (skip is { } from)
            url += $"&skip={from}";
        if (take is { } most)
            url += $"&take={most}";
        if (total)
            url += "&total=true";
        return state.SendAsAsync(person, HttpMethod.Get, url, null, cancellationToken);
    }

    // The record the server holds for the reach now: its value and whether it is active, or that there is none (404). Asked once, before the scenario first sets
    // one, so the cleanup can put back what was found.
    internal static async Task<ReachFound> Reach(ScenarioState state, CancellationToken cancellationToken)
    {
        var answer = await state.SendAsAsync(Permission.Settings, HttpMethod.Get, ReachRoute, null, cancellationToken).ConfigureAwait(false);
        if (answer.Status == 404)
            return new ReachFound(false, null, false);

        answer.Status.ShouldBe(200, answer.Body);
        using var json = answer.Json();
        return new ReachFound(true, json.RootElement.GetProperty("settingValue").GetString(), json.RootElement.GetProperty("isActive").GetBoolean());
    }

    // Sets the reach and switches the setting on: a value written to a setting that is off would not be read.
    internal static Task SetReach(ScenarioState state, string reach, CancellationToken cancellationToken)
        => PatchReach(state, new Dictionary<string, object?> { ["settingValue"] = reach, ["isActive"] = true }, cancellationToken);

    // A host that held no record of the reach needs the run owner's statement of the value the host registers, before anything is written: nothing stands in for it.
    internal static void RequireDeclaredReachIfNoRecord(ReachFound found)
    {
        if (!found.Exists)
            ScenarioHost.Required(ScenarioHost.DeclaredReachVariable);
    }

    // Puts back what the server held: the same value and the same active flag, exactly as read, even when the record was off. A record cannot be deleted, so a host
    // that held none ends with its record at the value the run owner states the host registers (FDW_SCENARIO_DECLARED_REACH), active, which is how a host with no record
    // behaves. Written only when the record now differs, then read back: a cleanup that did not leave the record as wanted fails the scenario.
    internal static async Task PutBackReach(ScenarioState state, ReachFound found, CancellationToken cancellationToken)
    {
        var wanted = found.Exists ? found : new ReachFound(true, ScenarioHost.Required(ScenarioHost.DeclaredReachVariable), true);
        if (await Reach(state, cancellationToken).ConfigureAwait(false) == wanted)
            return;

        var body = new Dictionary<string, object?> { ["isActive"] = wanted.IsActive };
        if (wanted.Value is not null)
            body["settingValue"] = wanted.Value;

        await PatchReach(state, body, cancellationToken).ConfigureAwait(false);
        (await Reach(state, cancellationToken).ConfigureAwait(false)).ShouldBe(wanted, "the cleanup leaves DescriptionSearchReach as it found it, or at the declared value when the host held no record");
    }

    private static async Task PatchReach(ScenarioState state, Dictionary<string, object?> body, CancellationToken cancellationToken)
    {
        var answer = await state.SendAsAsync(Permission.Settings, HttpMethod.Patch, ReachRoute, JsonSerializer.Serialize(body), cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        Interlocked.Exchange(ref _reachWrittenAt, Stopwatch.GetTimestamp());
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>The request bodies a scenario sends, in the shapes the routes take.</summary>
internal static class ScenarioBodies
{
    // Why a schedule: a policy is refused unless it states a workflow or a schedule, although an alert finds its policy by name only.
    internal static object Policy(string name, Guid scheduleId) => new
    {
        name,
        scheduleId,
        isEnabled = true,
        maxEscalationLevel = 1,
        cooldownMinutes = 0,
        maxRetries = 0,
        retryDelaySeconds = 0,
        levels = new[]
        {
            new
            {
                level = 1,
                name = "first",
                delayMinutes = 0,
                notificationChannel = ScenarioHost.Required(ScenarioHost.ChannelVariable),
                recipients = Array.Empty<object>(),
                severity = "Info",
            },
        },
    };

    // A manual schedule that is off: it gives the policy its scope and never starts a run.
    internal static object Schedule(string name, Subject pipeline) => new
    {
        name,
        pipelineId = pipeline.Id,
        pipelineName = pipeline.Name,
        schedulerType = "Manual",
        timeZoneId = "UTC",
        missedFireRule = "Skip",
        isEnabled = false,
        runRoles = ScenarioHost.Roles(ScenarioHost.RunRoleVariable),
    };

    // One SQL source for each row of the table, its output dropped: a graph with no destination needs no table of its own.
    internal static object Pipeline(string name, Guid organization, DataTable components) => new
    {
        name,
        orgId = organization,
        implementation = "Graph",
        isEnabled = true,
        linkCapacity = 10,
        maxParallelRuns = 1,
        overflowBehavior = "Refuse",
        components = components.Rows.Select(row => new
        {
            name = row["name"],
            kind = "SqlSource",
            settings = new
            {
                dataStore = ScenarioHost.Required(ScenarioHost.DataStoreVariable),
                script = row["query"],
                maxRows = 10,
                batchSize = 10,
                stage = int.Parse(row["stage"], CultureInfo.InvariantCulture),
            },
        }).ToArray(),
        links = Array.Empty<object>(),
        dropped = components.Rows.Select(row => new { component = row["name"], node = "output" }).ToArray(),
    };

    internal static object Evaluation(string name, string type, object[] parameters, object criteria, string escalation, string? policy) => new
    {
        name,
        type,
        isEnabled = true,
        firesOnEntry = false,
        parameters,
        rules = new[] { new { criteria, escalation, escalationPolicy = policy, notificationRules = Array.Empty<string>() } },
    };

    // Why a dictionary: the route calls the comparison "operator", which is a keyword.
    internal static object Condition(string field, string comparison, object value) => new Dictionary<string, object>(StringComparer.Ordinal)
    {
        ["field"] = field,
        ["operator"] = comparison,
        ["value"] = value,
    };

    // Why Manual: the trigger refuses a run that states no registered trigger source; a person starting a run is Manual, as the console sends it.
    internal static object Run(string pipeline) =>
        new { pipelineName = pipeline, triggerSource = "Manual", runRoles = ScenarioHost.Roles(ScenarioHost.RunRoleVariable) };
}

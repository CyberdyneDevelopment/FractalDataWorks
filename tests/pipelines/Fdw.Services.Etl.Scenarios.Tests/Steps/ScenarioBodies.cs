using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>The request bodies a scenario sends, in the shapes the routes take.</summary>
internal static class ScenarioBodies
{
    // An Alert policy (FDW-9493): its type and its own configuration, which needs no scope; a rule refers to it by the Id the route answers.
    internal static object AlertPolicy(string name) => new
    {
        name,
        type = "Alert",
        configuration = new
        {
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
        },
    };

    // A StopRun policy states nothing of its own.
    internal static object StopRunPolicy(string name) => new { name, type = "StopRun", configuration = new { } };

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

    // Why configuration is an object of its own (FDW-9546): the evaluation type reads its members, as GET /evaluations/types lists them under configurationFields.
    internal static object Evaluation(string name, string type, object configuration, object criteria, Guid policyId) => new
    {
        name,
        type,
        isEnabled = true,
        firesOnEntry = false,
        configuration,
        rules = new[] { new { criteria, policyId } },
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

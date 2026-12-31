using System;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>The request bodies of the scenarios of rights at a save (FDW-11040).</summary>
internal static class RightsAtASaveBodies
{
    internal static object Source(int value) => new
    {
        name = "read",
        kind = "SqlSource",
        settings = new
        {
            dataStore = ScenarioHost.Required(ScenarioHost.DataStoreVariable),
            script = $"SELECT {value} AS Id",
            maxRows = 10,
            batchSize = 10,
            stage = 1,
        },
    };

    // A schedule that never fires during a run: once a year, and disabled.
    internal static object Schedule(string name, Guid pipelineId, string pipeline, string[]? runRoles, object? runAs) => new
    {
        name,
        pipelineId,
        pipelineName = pipeline,
        schedulerType = "Cron",
        cronExpression = "0 0 3 1 1 ?",
        timeZoneId = "UTC",
        missedFireRule = "Skip",
        isEnabled = false,
        runRoles,
        runAs,
    };
}

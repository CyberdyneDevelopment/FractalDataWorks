using System;
using System.Collections.Generic;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The bodies the maintenance scenarios send.</summary>
internal static class MaintenanceBodies
{
    internal const string PurgeStep = "purge";
    internal const string StatisticsStep = "statistics";
    internal const string PlatformStore = "PlatformConfiguration";

    private const string Schema = "scenario";
    private const string StoreParameter = "MaintainedStore";

    // Two rows a batch, so the five old rows take three batches.
    private const int RowsInABatch = 2;

    internal static object PurgeAndStatistics(string name, Guid organization, Permission person) => Pipeline(
        name,
        organization,
        [],
        [Purge(person, PlatformStore), Statistics(person)],
        [new { from = new { component = PurgeStep, node = "done" }, to = new { component = StatisticsStep, node = "after" } }]);

    internal static object PurgeOfAGivenStore(string name, Guid organization, Permission person) => Pipeline(
        name,
        organization,
        [new { name = StoreParameter, dataType = "String", isRequired = true }],
        [Purge(person, new { parameter = StoreParameter })],
        []);

    /// <summary>A schedule that is due as soon as the scheduler sees it, and again only after a day.</summary>
    internal static object Schedule(string name, string pipeline, Guid pipelineId, Permission person, string? store) => new
    {
        name,
        pipelineName = pipeline,
        pipelineId,
        schedulerType = "Interval",
        intervalSeconds = 86400,
        timeZoneId = "UTC",
        missedFireRule = "Skip",
        isEnabled = true,
        runRoles = new[] { "DataEngineer", OwnRole(person) },
        parameters = store is null ? Array.Empty<object>() : [new { name = StoreParameter, value = store }],
    };

    private static object Pipeline(string name, Guid organization, object[] parameters, object[] components, object[] links) => new
    {
        name,
        orgId = organization,
        implementation = "Maintenance",
        isEnabled = true,
        linkCapacity = 10,
        maxParallelRuns = 1,
        overflowBehavior = "Refuse",
        parameters,
        components,
        links,
        dropped = Array.Empty<object>(),
    };

    private static object Purge(Permission person, object store) => new
    {
        name = PurgeStep,
        kind = "PurgeRows",
        settings = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["dataStore"] = store,
            ["path"] = Schema,
            ["container"] = Table(person),
            ["dateColumn"] = "WrittenAt",
            ["ageDays"] = 30,
            ["batchSize"] = RowsInABatch,
        },
    };

    private static object Statistics(Permission person) => new
    {
        name = StatisticsStep,
        kind = "UpdateStatistics",
        settings = new Dictionary<string, object>(StringComparer.Ordinal) { ["dataStore"] = PlatformStore, ["tables"] = $"{Schema}.{Table(person)}" },
    };

    // Each person has a table of their own, so the scenarios do not change each other's rows.
    private static string Table(Permission person) => person == Permission.MaintainGlobal ? "MaintenanceGlobal" : "MaintenanceTenant";

    // The role Fixture/people.sh makes for the person.
    private static string OwnRole(Permission person) => person == Permission.MaintainGlobal ? "scenario-maintenance-global-role" : "scenario-maintenance-role";
}

using System;
using System.Linq;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>The pipelines of the scenarios of a run that is refused (FDW-11040, FDW-11088).</summary>
internal static class RunPipelineBodies
{
    internal static object Graph(
        string name, Guid organization, object[] components, string[] sources, bool isEnabled = true, bool requireApprovalToRun = false,
        string overflowBehavior = "Refuse", object[]? parameters = null) => new
    {
        name,
        orgId = organization,
        implementation = "Graph",
        isEnabled,
        requireApprovalToRun,
        linkCapacity = 10,
        maxParallelRuns = 1,
        overflowBehavior,
        parameters = parameters ?? [],
        components,
        links = Array.Empty<object>(),
        // Why only the sources: an action component has no output to drop.
        dropped = sources.Select(source => (object)new { component = source, node = "output" }).ToArray(),
    };

    internal static object Source(string name, string script, int stage) => new
    {
        name,
        kind = "SqlSource",
        settings = new
        {
            dataStore = ScenarioHost.Required(ScenarioHost.DataStoreVariable),
            script,
            maxRows = 10,
            batchSize = 10,
            stage,
        },
    };

    internal static object Child(string pipeline, int stage) => new
    {
        name = "child",
        kind = "ExecutePipeline",
        settings = new { pipeline, awaitCompletion = true, failOnChildFailure = true, stage },
    };

    internal static object Ask(string continuation) => new
    {
        name = "ask",
        kind = "Ask",
        settings = new
        {
            rule = ScenarioHost.Required(ScenarioHost.AskRuleVariable),
            policy = ScenarioHost.Required(ScenarioHost.AskPolicyVariable),
            call = ScenarioHost.Required(ScenarioHost.AskCallVariable),
            kind = "Question",
            continuation,
            answerParameter = "answer",
            title = "A question",
            body = "Answer it.",
        },
    };

    internal static object AnswerParameter() => new { name = "answer", dataType = "String", isRequired = false };
}

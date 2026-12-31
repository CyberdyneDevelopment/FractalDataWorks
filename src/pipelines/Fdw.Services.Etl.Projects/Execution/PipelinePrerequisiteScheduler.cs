using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Projects.Abstractions.Configuration;
using Fdw.Services.Etl.Projects.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Projects.Execution;

/// <summary>
/// Runs the pipelines of one node in the order their prerequisites allow, never more than the stated number at once.
/// </summary>
/// <remarks>
/// A pipeline starts only when every pipeline it needs has succeeded. When a prerequisite fails, is cancelled, or is itself not run,
/// the pipelines that need it are never started. Nothing is assumed about a graph that cannot be run: a prerequisite that
/// names a pipeline outside the node, a cycle, or a limit below 1 fails the whole node with a logged message.
/// </remarks>
internal static class PipelinePrerequisiteScheduler
{
    /// <summary>Runs every pipeline once, honouring the prerequisites and the parallel limit.</summary>
    /// <param name="logger">The logger that records what the scheduler decided.</param>
    /// <param name="nodeName">The name of the node whose pipelines are run, for the log.</param>
    /// <param name="pipelineIds">The pipelines to run, in the order to prefer when several can start.</param>
    /// <param name="prerequisites">What each pipeline needs to have succeeded first.</param>
    /// <param name="maxParallelPipelines">The most pipelines that may run at once.</param>
    /// <param name="run">Runs one pipeline and returns how its run ended.</param>
    /// <param name="cancellationToken">Cancels the waiting; the token is passed to every run.</param>
    /// <returns>
    /// How the node's pipelines ended (FDW-6065): success when every one succeeded; else the first failure; else the first cancel, passed up whole. Or the failure
    /// that says why the graph cannot be run.
    /// </returns>
    [ReturnsResultCodes(41001)]
    [ReturnsResultCodeRange(31013, 31014)]
    internal static async Task<Result> Execute(
        ILogger<OrchestrationNodeOrchestrator> logger,
        string nodeName,
        IReadOnlyList<Guid> pipelineIds,
        IEnumerable<OrchestrationNodePipelinePrerequisiteConfiguration> prerequisites,
        int maxParallelPipelines,
        Func<Guid, CancellationToken, Task<Result>> run,
        CancellationToken cancellationToken = default)
    {
        if (maxParallelPipelines < 1)
        {
            return Failure.From(OrchestrationNodeOrchestratorLog<OrchestrationNodeOrchestrator>.MaxParallelPipelinesInvalid(logger, nodeName, maxParallelPipelines));
        }

        var ids = pipelineIds.Distinct().ToList();
        var graph = CheckGraph(logger, nodeName, ids, prerequisites);
        if (!graph.IsSuccess)
        {
            return graph;
        }

        var unsucceeded = await Drive(logger, nodeName, ids, BuildNeeds(ids, prerequisites), maxParallelPipelines, run, cancellationToken)
            .ConfigureAwait(false);
        if (unsucceeded.Count == 0)
        {
            return Result.Succeeded();
        }

        // A pipeline that was not run is not here: it was held back by one that did not succeed, which is.
        // The first failure is the node's answer; with none, the first run that did not succeed (a cancel). A result is a struct, so Find
        // answers a default one when nothing matches, not null.
        var firstFailure = unsucceeded.FindIndex(outcome => outcome.IsFailure);
        return unsucceeded[firstFailure >= 0 ? firstFailure : 0];
    }

    // Refuses a prerequisite outside the node and any cycle (the test the validator shares).
    [ReturnsResultCodes(31013, 41001)]
    private static Result CheckGraph(
        ILogger<OrchestrationNodeOrchestrator> logger,
        string nodeName,
        List<Guid> ids,
        IEnumerable<OrchestrationNodePipelinePrerequisiteConfiguration> prerequisites)
    {
        var members = ids.ToHashSet();
        foreach (var prerequisite in prerequisites)
        {
            if (!members.Contains(prerequisite.PipelineId) || !members.Contains(prerequisite.PrerequisitePipelineId))
            {
                return Failure.From(OrchestrationNodeOrchestratorLog<OrchestrationNodeOrchestrator>.PrerequisiteOutsideNode(
                        logger, nodeName, prerequisite.PipelineId, prerequisite.PrerequisitePipelineId));
            }
        }

        var cyclic = PipelinePrerequisiteGraph.FindCyclic(ids, prerequisites);
        return cyclic.Count > 0
            ? Failure.From(OrchestrationNodeConfigurationLog<OrchestrationNodeOrchestrator>.PrerequisiteCycleDetected(logger, nodeName, cyclic[0]))
            : Result.Succeeded();
    }

    // Maps each pipeline to the pipelines it needs; only called for a graph CheckGraph accepted, so every end is a member.
    private static Dictionary<Guid, List<Guid>> BuildNeeds(
        List<Guid> ids,
        IEnumerable<OrchestrationNodePipelinePrerequisiteConfiguration> prerequisites)
    {
        var needs = ids.ToDictionary(id => id, _ => new List<Guid>());
        foreach (var prerequisite in prerequisites)
        {
            needs[prerequisite.PipelineId].Add(prerequisite.PrerequisitePipelineId);
        }

        return needs;
    }

    // Starts what can start, waits for one to finish, repeats until nothing is running and nothing more can start. Returns the outcome of each run that did not
    // succeed, in the order they ended.
    private static async Task<List<Result>> Drive(
        ILogger<OrchestrationNodeOrchestrator> logger,
        string nodeName,
        List<Guid> ids,
        Dictionary<Guid, List<Guid>> needs,
        int limit,
        Func<Guid, CancellationToken, Task<Result>> run,
        CancellationToken cancellationToken)
    {
        var states = ids.ToDictionary<Guid, Guid, IPipelineRunState>(id => id, _ => PipelineRunStates.Waiting);
        var unsucceeded = new List<Result>();
        var finished = Channel.CreateUnbounded<(Guid PipelineId, bool Threw, Result Outcome)>();
        var started = new List<Task>();
        var running = 0;
        try
        {
            while (true)
            {
                MarkBlockedAsNotRun(logger, nodeName, ids, needs, states);
                foreach (var id in ids.Where(id => IsRunnable(id, needs, states)).Take(limit - running).ToList())
                {
                    states[id] = PipelineRunStates.Running;
                    running++;
                    started.Add(RunOne(id, run, finished.Writer, cancellationToken));
                }

                if (running == 0)
                {
                    return unsucceeded;
                }

                var done = await finished.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                running--;
                if (!done.Threw && done.Outcome.IsSuccess)
                {
                    states[done.PipelineId] = PipelineRunStates.Succeeded;
                    continue;
                }

                // Failed here means it did not succeed: a failed run and a cancelled one both hold back the pipelines that need it. A run that threw has no
                // outcome; its exception is thrown when the runs are awaited below.
                states[done.PipelineId] = PipelineRunStates.Failed;
                if (!done.Threw)
                {
                    unsucceeded.Add(done.Outcome);
                }
            }
        }
        finally
        {
            await Task.WhenAll(started).ConfigureAwait(false);
        }
    }

    private static bool IsRunnable(Guid id, Dictionary<Guid, List<Guid>> needs, Dictionary<Guid, IPipelineRunState> states) =>
        states[id].WaitsToStart && needs[id].All(need => states[need].Succeeded);

    // A waiting pipeline whose prerequisite failed or was not run can never start; this carries that down the chain.
    private static void MarkBlockedAsNotRun(
        ILogger<OrchestrationNodeOrchestrator> logger,
        string nodeName,
        List<Guid> ids,
        Dictionary<Guid, List<Guid>> needs,
        Dictionary<Guid, IPipelineRunState> states)
    {
        bool changed;
        do
        {
            changed = false;
            foreach (var id in ids.Where(id => states[id].WaitsToStart))
            {
                var blockedBy = needs[id].Where(need => states[need].BlocksDependents).ToList();
                if (blockedBy.Count == 0)
                {
                    continue;
                }

                states[id] = PipelineRunStates.NotRun;
                OrchestrationNodeOrchestratorLog<OrchestrationNodeOrchestrator>.PipelineNotStartedPrerequisiteNotMet(logger, nodeName, id, blockedBy[0]);
                changed = true;
            }
        }
        while (changed);
    }

    // Runs one pipeline and always reports back, so the loop never waits for a run that threw; a run that threw reports that it threw, and its outcome is not
    // read (it has none: the success it carries is only the slot's value).
    private static async Task RunOne(
        Guid id,
        Func<Guid, CancellationToken, Task<Result>> run,
        ChannelWriter<(Guid PipelineId, bool Threw, Result Outcome)> finished,
        CancellationToken cancellationToken)
    {
        try
        {
            finished.TryWrite((id, false, await run(id, cancellationToken).ConfigureAwait(false)));
        }
        catch
        {
            finished.TryWrite((id, true, Result.Succeeded()));
            throw;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>A reporter of FlowRunReporting.feature that keeps each record's name, id and parent, so a step can say which record another is under (FDW-2060).</summary>
internal sealed class TreeFlowReporter : IFlowReporter
{
    private readonly object _gate = new();

    /// <summary>Gets each record started: its name, the id the run made and the record it is under.</summary>
    public List<(string Name, Guid Id, Guid? Parent)> Started { get; } = [];

    /// <summary>Gets each flow reported, as the record's name and its components' names.</summary>
    public List<string> Events { get; } = [];

    /// <inheritdoc />
    public Task StepStarting(Guid step, string stepName, Guid? parent, CancellationToken cancellationToken = default)
    {
        // Why the tracker's rule here: a record the real tracker refuses (FDW-2176: a Stage inside a Stage) is not written and the run goes on, so a double
        // that does not apply the rule sees records the run would never leave.
        if (parent is not null && !ExecutionItemTypes.Stage.CanContain(ExecutionItemTypes.Stage))
        {
            return Task.CompletedTask;
        }

        lock (_gate)
        {
            Started.Add((stepName, step, parent));
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StepFinished(Guid stage, IGenericResult outcome, DateTimeOffset endedAt, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StepCancelled(Guid stage, DateTimeOffset endedAt, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task DestinationCommitted(Guid stage, DestinationCommit commit, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task FlowFinished(Guid stage, FlowRunReport report, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            Events.Add($"{Started.Single(started => started.Id == stage).Name}: {string.Join(",", report.Components.Select(component => component.Name).OrderBy(name => name, StringComparer.Ordinal))}");
        }

        return Task.CompletedTask;
    }
}

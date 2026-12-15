using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>A reporter of the load destination features that keeps what each destination reported it committed (FDW-3785, FDW-4988), and nothing else.</summary>
internal sealed class CommitFlowReporter : IFlowReporter
{
    /// <summary>Gets what was committed, in the order reported.</summary>
    public List<DestinationCommit> Commits { get; } = [];

    /// <inheritdoc />
    public Task StepStarting(Guid step, string stepName, Guid? parent, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StepFinished(Guid stage, IGenericResult outcome, DateTimeOffset endedAt, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StepCancelled(Guid stage, DateTimeOffset endedAt, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task FlowFinished(Guid stage, FlowRunReport report, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task DestinationCommitted(Guid stage, DestinationCommit commit, CancellationToken cancellationToken = default)
    {
        Commits.Add(commit);
        return Task.CompletedTask;
    }
}

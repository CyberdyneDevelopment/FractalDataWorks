using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>A reporter of FlowRunReporting.feature that writes each report as a line (FDW-1602, FDW-9639): a step's start says which step it runs under.</summary>
internal sealed class RecordingFlowReporter : IFlowReporter
{
    private Guid? _outer;

    /// <summary>Gets the lines, in the order reported.</summary>
    public List<string> Calls { get; } = [];

    /// <inheritdoc />
    public Task StepStarting(Guid step, string stepName, Guid? parent, CancellationToken cancellationToken = default)
    {
        _outer = string.Equals(stepName, "outer", StringComparison.Ordinal) ? step : _outer;
        Calls.Add($"start {stepName} under {(parent is { } stated ? (stated == _outer ? "outer" : "other") : "run")}");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StepFinished(Guid stage, IGenericResult outcome, DateTimeOffset endedAt, CancellationToken cancellationToken = default)
    {
        Calls.Add($"finish {(outcome.IsSuccess ? "ok" : "failed")}");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StepCancelled(Guid stage, DateTimeOffset endedAt, CancellationToken cancellationToken = default)
    {
        Calls.Add("cancelled");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task FlowFinished(Guid stage, FlowRunReport report, CancellationToken cancellationToken = default)
    {
        Calls.Add($"flow {report.Components.Count}");
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task DestinationCommitted(Guid stage, DestinationCommit commit, CancellationToken cancellationToken = default)
    {
        Calls.Add($"committed {commit.Destination} {commit.RowsCommitted}{(commit.TargetEmptied ? " emptied" : string.Empty)}");
        return Task.CompletedTask;
    }
}

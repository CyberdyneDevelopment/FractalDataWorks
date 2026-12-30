using System;
using Fdw.Services.Etl.Execution.Claims;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// One run in the scheduler's list: in flight, or waiting for its turn (FDW-3097).
/// </summary>
/// <param name="Run">Which run it is.</param>
/// <param name="QueuedAt">When the scheduler accepted the run.</param>
/// <param name="StartedAt">When the run started, or <see langword="null"/> for a run that has not.</param>
/// <param name="Waiting">Why the run cannot start now, or <see langword="null"/> for a run in flight.</param>
public sealed record PipelineRunQueueEntry(PipelineRunIdentity Run, DateTimeOffset QueuedAt, DateTimeOffset? StartedAt, PipelineRunBlock? Waiting)
{
    /// <summary>Gets the key the run's pipeline states for it (FDW-8012), or <see langword="null"/> as <see cref="PipelineRunClaim.StatedKey"/>.</summary>
    public string? StatedKey { get; init; }

    /// <summary>Gets where the run's claim stands (FDW-8012): a run in flight whose state is <c>Waiting</c> holds its place and waits for its claim. <see langword="null"/> while it holds no claim and asks for none.</summary>
    public IPipelineRunClaimState? ClaimState { get; init; }
}

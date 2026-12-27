using System;
using Fdw.Results;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>A piece of a run's stream that could not be written, as the host is told of it.</summary>
public sealed class RunPieceFailure
{
    /// <summary>Gets the run that made the piece.</summary>
    public required Guid ExecutionId { get; init; }

    /// <summary>Gets the tenant the run runs in.</summary>
    public required Guid TenantId { get; init; }

    /// <summary>Gets one of <see cref="RunStreamKinds"/>.</summary>
    public required string Kind { get; init; }

    /// <summary>Gets the step the piece is about, or <see langword="null"/>.</summary>
    public string? StepName { get; init; }

    /// <summary>Gets the piece's text, or <see langword="null"/>. It is the person's: a host reads it to tell its own pieces apart, and does not log it.</summary>
    public string? Text { get; init; }

    /// <summary>Gets how many times the piece has been tried, from 1.</summary>
    public required int Attempt { get; init; }

    /// <summary>Gets why it could not be written.</summary>
    public required IGenericResult Failure { get; init; }
}

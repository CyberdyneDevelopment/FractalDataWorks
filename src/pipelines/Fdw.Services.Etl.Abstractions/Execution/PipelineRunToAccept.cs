using System;
using System.Collections.Generic;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>A pipeline run to accept (FDW-10331).</summary>
public sealed record PipelineRunToAccept
{
    /// <summary>Gets the request, with its execution id and tenant set.</summary>
    public required PipelineExecutionRequest Request { get; init; }

    /// <summary>Gets the run mode of the pipeline's type.</summary>
    public required string? RunMode { get; init; }

    /// <summary>Gets the display name of the execution item.</summary>
    public required string ItemName { get; init; }

    /// <summary>Gets the start facts of the execution item.</summary>
    public required IReadOnlyDictionary<string, object?> Facts { get; init; }

    /// <summary>Gets the correlation id.</summary>
    public string? CorrelationId { get; init; }

    /// <summary>Gets the parent execution.</summary>
    public Guid? ParentExecutionId { get; init; }

    /// <summary>Gets the time the run is due.</summary>
    public DateTimeOffset? DueAt { get; init; }

    /// <summary>Gets whether only the copy that accepts the run may start it.</summary>
    public bool StaysOnThisCopy { get; init; }

    /// <summary>Gets the parameters to record on the run.</summary>
    public IReadOnlyDictionary<string, object?>? GivenParameters { get; init; }

    /// <summary>Gets whether the run waits for approval.</summary>
    public bool WaitsForApproval { get; init; }

    /// <summary>Gets the key of the scheduled fire; none for a run no schedule fired.</summary>
    public PipelineFireKey? Key { get; init; }
}

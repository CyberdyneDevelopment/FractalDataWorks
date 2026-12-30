using System;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>An accepted pipeline run (FDW-10331).</summary>
/// <remarks>The host leaves the start to the caller until this is disposed.</remarks>
public sealed class PipelineRunAccepted : IDisposable
{
    private readonly Action? _letGo;

    /// <summary>Initializes a new instance of the <see cref="PipelineRunAccepted"/> class.</summary>
    /// <param name="executionId">The run.</param>
    /// <param name="request">The stored request; none when an earlier call has the run.</param>
    /// <param name="letGo">Runs on dispose.</param>
    public PipelineRunAccepted(Guid executionId, PipelineExecutionRequest? request, Action? letGo)
    {
        ExecutionId = executionId;
        Request = request;
        _letGo = letGo;
    }

    /// <summary>Gets the run's execution id.</summary>
    public Guid ExecutionId { get; }

    /// <summary>Gets the stored request; none when an earlier call for the same fire has the run.</summary>
    public PipelineExecutionRequest? Request { get; }

    /// <inheritdoc />
    public void Dispose() => _letGo?.Invoke();
}

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Buffering;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// What the end and the start of a pipeline run record on the run's execution item and its row in the metrics table (FDW-9639): every member records and
/// returns nothing, so it is <see cref="BufferedAttribute"/>. The run reports through the generated <c>BufferedPipelineRunRecords</c>, a writer of the run
/// (<see cref="BufferScopes.Run"/>): the move to Running is queued ahead of the end, in the one writer, so the records are written in the order the run made
/// them (what the run was given first), and the run drains the writer before anything at its end reads what it wrote.
/// </summary>
/// <remarks>A record that cannot be written is logged by the inner writer with its own line and the run goes on: the records describe the run, they do not gate it.</remarks>
[Buffered]
internal interface IPipelineRunRecords
{
    /// <summary>Records what the run was given (FDW-1756): the data of its <c>parameters.given</c> event, which the run queues first, ahead of its move to Running.</summary>
    /// <param name="executionId">The run.</param>
    /// <param name="pipelineName">The run's pipeline, for the line that says the record could not be written.</param>
    /// <param name="given">What the run was given, as its request carries it.</param>
    /// <param name="cancellationToken">Ends the caller's wait for room in the queue.</param>
    /// <returns>A task that completes when the record is queued.</returns>
    Task GivenParameters(Guid executionId, string pipelineName, IReadOnlyDictionary<string, object?> given, CancellationToken cancellationToken = default);

    /// <summary>Records that the run is running: Triggered, Initialized and Running in that order, each only after the one before it was recorded, and then the moment it started on its metrics row.</summary>
    /// <param name="executionId">The run.</param>
    /// <param name="startedAt">The moment the run reached Running, taken when the run made the call.</param>
    /// <param name="isTriggered">Whether the run is Triggered already.</param>
    /// <param name="cancellationToken">Ends the caller's wait for room in the queue.</param>
    /// <returns>A task that completes when the record is queued.</returns>
    Task Running(Guid executionId, DateTimeOffset startedAt, bool isTriggered, CancellationToken cancellationToken = default);

    /// <summary>Records the kind of a failure on the run (FDW-3862), which an evaluation counts.</summary>
    /// <param name="executionId">The run.</param>
    /// <param name="failure">The failure the run ended with.</param>
    /// <param name="cancellationToken">Ends the caller's wait for room in the queue.</param>
    /// <returns>A task that completes when the record is queued.</returns>
    Task FailureKind(Guid executionId, IGenericResult failure, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records how the run ended: its row in the metrics table, then its execution item completed. The caller has read that the run is not already closed (the
    /// recovery of half-done runs may end it first, FDW-6986).
    /// </summary>
    /// <param name="end">How the run ended.</param>
    /// <param name="cancellationToken">Ends the caller's wait for room in the queue.</param>
    /// <returns>A task that completes when the record is queued.</returns>
    Task Ended(PipelineRunEnd end, CancellationToken cancellationToken = default);
}

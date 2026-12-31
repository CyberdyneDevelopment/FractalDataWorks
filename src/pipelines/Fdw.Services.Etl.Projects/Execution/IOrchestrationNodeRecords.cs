using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Buffering;

namespace Fdw.Services.Etl.Projects.Execution;

/// <summary>
/// What an orchestration run records on the execution items of its nodes (FDW-9639): the root and each child moved to Running, and each closed with how it
/// ended. Every member records and returns nothing, so it is <see cref="BufferedAttribute"/>: the orchestrator records through the generated
/// <c>BufferedOrchestrationNodeRecords</c>, a writer of the orchestration run (<see cref="BufferScopes.Run"/>), in the order the run made the records, and
/// drains it before it tells anyone the run ended.
/// </summary>
/// <remarks>
/// A child's item is created by the orchestrator itself, not here: the pipelines the child runs are started under it, so its creation gates their writes and is
/// made while the orchestrator waits. A record that cannot be written is logged by the inner writer and the run goes on, as before.
/// </remarks>
[Buffered]
public interface IOrchestrationNodeRecords
{
    /// <summary>Records that the orchestration run is running.</summary>
    /// <param name="executionId">The root execution item.</param>
    /// <param name="cancellationToken">Ends the caller's wait for room in the queue.</param>
    /// <returns>A task that completes when the record is queued.</returns>
    Task RootRunning(Guid executionId, CancellationToken cancellationToken = default);

    /// <summary>Records that a child node is running.</summary>
    /// <param name="childItemId">The child's execution item.</param>
    /// <param name="cancellationToken">Ends the caller's wait for room in the queue.</param>
    /// <returns>A task that completes when the record is queued.</returns>
    Task ChildRunning(Guid childItemId, CancellationToken cancellationToken = default);

    /// <summary>Records how a child node ended.</summary>
    /// <param name="childItemId">The child's execution item.</param>
    /// <param name="outcome">How the child ended. A success closes the item Completed, a failure Failed and a cancel Cancelled (FDW-6065); the item keeps the outcome's message.</param>
    /// <param name="cancellationToken">Ends the caller's wait for room in the queue.</param>
    /// <returns>A task that completes when the record is queued.</returns>
    Task ChildEnded(Guid childItemId, Result outcome, CancellationToken cancellationToken = default);

    /// <summary>Records how the orchestration run ended.</summary>
    /// <param name="executionId">The root execution item.</param>
    /// <param name="outcome">How the run ended. A success closes the item Completed, a failure Failed and a cancel Cancelled (FDW-6065); the item keeps the outcome's message.</param>
    /// <param name="cancellationToken">Ends the caller's wait for room in the queue.</param>
    /// <returns>A task that completes when the record is queued.</returns>
    Task RootEnded(Guid executionId, Result outcome, CancellationToken cancellationToken = default);
}

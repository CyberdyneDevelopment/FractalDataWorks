using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Etl.Abstractions.Execution;

/// <summary>A stream that writes the pieces of a run this host carries out in the background, in the order they were made, whoever in the host made them.</summary>
/// <remarks>A read of a run's pieces on that host waits for the ones made before it, so it finds what the run has already said.</remarks>
public interface IQueuedRunStream : IRunStream
{
    /// <summary>Waits until every piece the run made so far on this host is written or the host has answered its failure.</summary>
    /// <param name="executionId">The run.</param>
    /// <param name="cancellationToken">Ends the wait, not the writes.</param>
    /// <returns>Success, also for a run with no piece waiting; or the failure that stops the run.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result> Settled(Guid executionId, CancellationToken cancellationToken = default);
}

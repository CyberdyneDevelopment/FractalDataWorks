using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Buffering;

/// <summary>A buffered writer as its scope's end and its tests see it (FDW-9639): what it has not yet written, a wait for what it holds, and its drain.</summary>
public interface IBufferedWriter
{
    /// <summary>Gets the name of the interface the writer writes, for its log lines.</summary>
    string Writer { get; }

    /// <summary>Gets how many calls the writer has queued and not yet written.</summary>
    int Unwritten { get; }

    /// <summary>
    /// Waits until every call queued before this one has been written (a failed write counts as written: it was logged). The writer stays open: this is
    /// the seam a test awaits a scope's writes through.
    /// </summary>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>A task that completes when those calls are written.</returns>
    Task Flushed(CancellationToken cancellationToken = default);

    /// <summary>
    /// Ends the writer and waits for what it holds to be written, at most for the drain limit its registration states: past it, one Warning says how many
    /// calls were not written. A call made after the drain began is refused and logged.
    /// </summary>
    /// <param name="cancellationToken">Ends the wait sooner: the host's stop grace period, for a Host-scoped writer.</param>
    /// <returns>How many calls were not written; 0 when every call was.</returns>
    Task<int> Drain(CancellationToken cancellationToken = default);
}

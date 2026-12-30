using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;

namespace Fdw.Services.Buffering;

/// <summary>What a call into a buffered writer's full queue does (FDW-9639): one option of <see cref="FullQueueRules"/>, stated by each registration.</summary>
public interface IFullQueueRule : ITypeOption<int, IFullQueueRule>
{
    /// <summary>Takes room in a full queue for one call made by an awaiting caller.</summary>
    /// <param name="room">The queue's room: one count for each call it can still hold.</param>
    /// <param name="cancellationToken">Ends the caller's wait.</param>
    /// <returns><see langword="true"/> when the call has room and is queued; <see langword="false"/> when it is refused.</returns>
    Task<bool> WhenFull(SemaphoreSlim room, CancellationToken cancellationToken = default);

    /// <summary>Takes room in a full queue for one call whose caller cannot await (a member that returns <see langword="void"/>).</summary>
    /// <param name="room">The queue's room.</param>
    /// <returns><see langword="true"/> when the call has room and is queued; <see langword="false"/> when it is refused.</returns>
    bool WhenFullNow(SemaphoreSlim room);
}

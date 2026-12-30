using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Data.Abstractions;

/// <summary>
/// Looks at the configuration changes other hosts have published, now, and drops from this host's result cache what changed (FDW-8238).
/// </summary>
/// <remarks>
/// A host's cache is right as of its last look, and a look is made every poll interval. A caller that has just been told "not found" by
/// a read this host cached asks for a look and reads again, so a write another host made a moment ago is found without waiting for the
/// next tick. The look is the one the host's change poller makes on its timer; it is never a second way of reading.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface ICacheChangeObserver
{
    /// <summary>Looks once at the published changes and drops from the cache every tag whose token changed since the last look.</summary>
    /// <param name="cancellationToken">A token to cancel the look.</param>
    /// <returns>The tags dropped by this look, none when nothing changed or on the first look; the read's own failure when the published changes could not
    /// be read, which is never "nothing changed".</returns>
    Task<Result<IReadOnlyList<string>>> Observe(CancellationToken cancellationToken = default);
}

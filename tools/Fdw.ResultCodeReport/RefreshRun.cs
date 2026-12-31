using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;

namespace Fdw.ResultCodeReport;

/// <summary>
/// Refreshes the exact lists that name a moved number over a loaded solution, checks the result, and writes it (FDW-6097).
/// </summary>
/// <remarks>
/// <para>
/// Order: readiness of every project; the findings of FDW065 on the loaded solution; the refresh, in memory, and the patch of what it changes; the
/// checks (each changed file is inside the include folders and differs from its original only by attribute lines); a second pass over the refreshed
/// solution, which must change nothing; the findings of FDW065 on it, which must hold nothing new and nothing inside a rewritten member; and only then
/// the write. A refusal at any step after the refresh is an exit code and a reason, and the report and the patch are still given: nothing is written.
/// There is no dry-run mode: the write is the run, in a worktree, for review.
/// </para>
/// </remarks>
public static class RefreshRun
{
    /// <summary>Runs the refresh over the solution.</summary>
    /// <param name="solution">The loaded solution.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="moves">The moves file.</param>
    /// <param name="progress">Called with a line as the run goes.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How the run ended.</returns>
    public static async Task<RefreshOutcome> Run(Solution solution, RefreshArguments arguments, MovesFile moves, Action<string> progress, CancellationToken cancellationToken)
    {
        var session = new RefreshSession(solution, arguments, moves, progress);
        if (await session.Prepare(cancellationToken).ConfigureAwait(false) is { } notReady)
        {
            return notReady;
        }

        if (await session.Refresh(cancellationToken).ConfigureAwait(false) is { } notRefreshed)
        {
            return notRefreshed;
        }

        if (await session.Check(cancellationToken).ConfigureAwait(false) is { } notChecked)
        {
            return notChecked;
        }

        if (await session.SecondPass(cancellationToken).ConfigureAwait(false) is { } notSettled)
        {
            return notSettled;
        }

        if (await session.Proof(cancellationToken).ConfigureAwait(false) is { } notProved)
        {
            return notProved;
        }

        return await session.Write(cancellationToken).ConfigureAwait(false);
    }
}

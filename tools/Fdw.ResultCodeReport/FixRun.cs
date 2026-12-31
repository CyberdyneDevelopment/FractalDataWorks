using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;

namespace Fdw.ResultCodeReport;

/// <summary>
/// Applies the result-code fix over a loaded solution, checks it, and writes it (FDW-5794).
/// </summary>
/// <remarks>
/// <para>
/// Order: readiness of every project; analysis of the projects that hold included files; the fix, in memory, pass after pass until one
/// changes nothing (FDW-10162); the checks (each changed file is inside the include folders and differs from its original only by
/// attribute lines and the Fdw.Results using, in its encoding and line endings); and only then the write. A refusal
/// at any step is an exit code and a reason and nothing is written. There is no dry-run mode: the write is the run, in a worktree, for
/// review.
/// </para>
/// </remarks>
public static class FixRun
{
    /// <summary>Runs the fix over the solution.</summary>
    /// <param name="solution">The loaded solution.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="progress">Called with a line as the run goes.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How the run ended.</returns>
    public static async Task<FixOutcome> Run(Solution solution, FixArguments arguments, Action<string> progress, CancellationToken cancellationToken)
    {
        var session = new FixSession(solution, arguments, progress);
        if (await session.Prepare(cancellationToken).ConfigureAwait(false) is { } notReady)
        {
            return notReady;
        }

        if (await session.Fix(cancellationToken).ConfigureAwait(false) is { } notFixed)
        {
            return notFixed;
        }

        if (await session.Check(cancellationToken).ConfigureAwait(false) is { } notChecked)
        {
            return notChecked;
        }

        return await session.Write(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The domain folder of a path: the folder under the first src folder, or a marker for a path with none.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The domain folder.</returns>
    public static string DomainOf(string? path)
    {
        var parts = (path ?? string.Empty).Replace('\\', '/').Split('/');
        var src = Array.IndexOf(parts, "src");
        return src >= 0 && src + 1 < parts.Length - 1 ? parts[src + 1] : NoSrcFolder;
    }

    // Declared once: a marker for a file with no src folder above it; never a valid domain.
    private const string NoSrcFolder = "(no src folder)";
}

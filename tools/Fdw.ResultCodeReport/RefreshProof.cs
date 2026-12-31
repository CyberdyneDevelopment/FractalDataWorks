using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Fdw.ResultCodeReport;

/// <summary>The proof on FDW065 that a refresh makes nothing worse (FDW-6097).</summary>
/// <remarks>
/// Why not "after equals before": run on a renumbered source, the stale lists make FDW065 fire before the refresh, so the refresh is meant to take
/// findings away. What it must never do is add one, or leave one inside a member it rewrote (a rewritten list that still does not hold what the
/// member returns). The count back at its baseline is checked by the person after the contract bands are narrowed by hand.
/// </remarks>
public static class RefreshProof
{
    /// <summary>Why the refreshed solution is not accepted; empty when it is.</summary>
    /// <param name="before">The findings on the loaded solution.</param>
    /// <param name="after">The findings on the refreshed solution.</param>
    /// <param name="rewritten">The lines of the members the run rewrote, in the refreshed solution.</param>
    /// <returns>The refusals.</returns>
    public static IReadOnlyList<string> Refusals(IReadOnlyList<RefreshFinding> before, IReadOnlyList<RefreshFinding> after, IReadOnlyList<RefreshSpan> rewritten)
    {
        var known = new HashSet<RefreshFinding>(before);
        var refusals = new List<string>();
        foreach (var finding in after)
        {
            if (rewritten.Any(span => string.Equals(span.File, finding.File, StringComparison.Ordinal) && finding.Line >= span.FirstLine && finding.Line <= span.LastLine))
            {
                refusals.Add(Where(finding) + ": a finding of FDW065 inside a member the run rewrote");
            }
            else if (!known.Contains(finding))
            {
                refusals.Add(Where(finding) + ": a finding of FDW065 the loaded solution did not have");
            }
        }

        return refusals;
    }

    private static string Where(RefreshFinding finding) =>
        finding.File + ":" + finding.Line.ToString(CultureInfo.InvariantCulture) + " " + finding.Message;
}

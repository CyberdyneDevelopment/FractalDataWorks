using System.Collections.Generic;
using System.Linq;
using Fdw.CodeFixes;

namespace Fdw.ResultCodeReport;

/// <summary>Counts, for each row of the moves file, the members it touched (FDW-6097).</summary>
/// <remarks>
/// Attribution is by number, which is all a list holds. A member rewritten counts for the rows whose old number its list named and whose new number
/// its recomputed list holds, so a row that shares an old number with a message that moved elsewhere is not credited with the rewrite. A member left
/// for a person, and one that needed nothing, count for every row whose old number its list named: nothing but the number tells two such rows apart.
/// </remarks>
internal static class RefreshRowCounts
{
    /// <summary>The report line of each row.</summary>
    /// <param name="rows">The rows, with where each stands in the source.</param>
    /// <param name="members">Every member whose list names a moved number.</param>
    /// <returns>One line per row, in the order of the rows.</returns>
    public static List<RefreshRowReport> Of(List<(MoveRow Row, RefreshRowState State, List<string> Candidates)> rows, IReadOnlyList<ResultCodeRefreshMember> members) =>
        [.. rows.Select(entry => new RefreshRowReport(
            entry.Row.Describe(),
            entry.Row.Old,
            entry.Row.New,
            entry.State,
            entry.Candidates,
            members.Count(member => Rewrote(member, entry.Row)),
            members.Count(member => member.Outcome == ResultCodeRefreshOutcome.LeftForAPerson && member.MovedNumbers.Contains(entry.Row.Old)),
            members.Count(member => member.Outcome == ResultCodeRefreshOutcome.Unchanged && member.MovedNumbers.Contains(entry.Row.Old))))];

    private static bool Rewrote(ResultCodeRefreshMember member, MoveRow row) =>
        member is { Outcome: ResultCodeRefreshOutcome.Rewritten, Recomputed: { } recomputed } &&
        member.MovedNumbers.Contains(row.Old) &&
        Holds(recomputed, row.New);

    // The text is single codes and ranges joined by semicolons, as ResultCodeSet.ToText writes it.
    private static bool Holds(string text, int number) =>
        text.Split(';', System.StringSplitOptions.RemoveEmptyEntries).Select(part => part.Split('-')).Any(bounds =>
            int.Parse(bounds[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture) <= number &&
            number <= int.Parse(bounds[bounds.Length - 1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture));
}

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Fdw.Analyzers;

namespace Fdw.CodeFixes;

/// <summary>
/// Decides, for one member, whether its written list may be rewritten to the list worked out again from the source (FDW-6097).
/// </summary>
/// <remarks>
/// <para>
/// Three tests, each stated in the reason of a member that fails it, and all three must hold:
/// </para>
/// <list type="number">
/// <item><description>every number the recomputed list lost is the old number of a row that the written list names;</description></item>
/// <item><description>every number it gained is a new number of a row whose old number the written list names;</description></item>
/// <item><description>every old number of a row that the written list names is accounted for in the recomputed list: it holds the number itself (another message that did not
/// move carries it) or a new number of it. Without this a member that stopped returning the message at all would lose the number with no word.</description></item>
/// </list>
/// <para>
/// So the rewrite is the written list with each moved number replaced by the new numbers the recomputed list holds, and a number that a message
/// which did not move still carries stays beside them. A list that holds the same codes as the recomputed one needs nothing.
/// </para>
/// </remarks>
internal static class ResultCodeRefreshDecision
{
    /// <summary>Applies the three tests.</summary>
    /// <param name="written">Everything the member declares: its exact lists and its ranges.</param>
    /// <param name="named">The old numbers of the moves that the member's exact lists name.</param>
    /// <param name="recomputed">The list worked out again from the source.</param>
    /// <param name="moves">The moves.</param>
    /// <returns>The outcome, and for a member left for a person the reasons it failed.</returns>
    public static (ResultCodeRefreshOutcome Outcome, string? Reason) Decide(ResultCodeSet written, List<int> named, ResultCodeSet recomputed, ResultCodeMoves moves)
    {
        var reasons = new List<string>();
        var olds = SetOf(named);
        var news = SetOf(named.SelectMany(moves.NewNumbersOf));
        if (olds.Missing(recomputed.Missing(written)) is { IsEmpty: false } lacks)
        {
            reasons.Add("the recomputed list lacks " + lacks + ", which the written list holds");
        }

        if (news.Missing(written.Missing(recomputed)) is { IsEmpty: false } gains)
        {
            reasons.Add("the recomputed list gains " + gains + ", which the written list does not hold");
        }

        foreach (var old in named.Where(old => !recomputed.Contains(old) && !moves.NewNumbersOf(old).Any(recomputed.Contains)))
        {
            reasons.Add("the written list holds " + old.ToString(CultureInfo.InvariantCulture) + ", and the recomputed list holds neither " + old.ToString(CultureInfo.InvariantCulture) + " nor a new number of it");
        }

        if (reasons.Count > 0)
        {
            return (ResultCodeRefreshOutcome.LeftForAPerson, string.Join("; ", reasons));
        }

        return written.Covers(recomputed) && recomputed.Covers(written) ? (ResultCodeRefreshOutcome.Unchanged, null) : (ResultCodeRefreshOutcome.Rewritten, null);
    }

    /// <summary>Gives a line its new numbers: each moved number is replaced where it stood by the new numbers the recomputed list gained, and kept when the recomputed list still holds it.</summary>
    /// <param name="line">The numbers of the line, in the order written.</param>
    /// <param name="written">Everything the member declares.</param>
    /// <param name="recomputed">The list worked out again from the source.</param>
    /// <param name="moves">The moves.</param>
    /// <returns>The numbers the line holds after the rewrite.</returns>
    public static List<int> Rewrite(IReadOnlyList<int> line, ResultCodeSet written, ResultCodeSet recomputed, ResultCodeMoves moves)
    {
        var gained = written.Missing(recomputed);
        var rewritten = new List<int>();
        foreach (var number in line)
        {
            if (recomputed.Contains(number) && !rewritten.Contains(number))
            {
                rewritten.Add(number);
            }

            rewritten.AddRange(moves.NewNumbersOf(number).Where(added => gained.Contains(added) && !rewritten.Contains(added)));
        }

        return rewritten;
    }

    /// <summary>Reads the text of <see cref="ResultCodeSet.ToText"/> back into a set.</summary>
    /// <param name="text">Single codes and ranges joined by semicolons; empty for no code.</param>
    /// <returns>The set.</returns>
    public static ResultCodeSet Parse(string text) =>
        ResultCodeSet.Of(text.Split(Separators, System.StringSplitOptions.RemoveEmptyEntries).Select(part =>
        {
            var bounds = part.Split('-');
            return (int.Parse(bounds[0], NumberStyles.None, CultureInfo.InvariantCulture), int.Parse(bounds[bounds.Length - 1], NumberStyles.None, CultureInfo.InvariantCulture));
        }));

    private static readonly char[] Separators = [';'];

    private static ResultCodeSet SetOf(IEnumerable<int> numbers) => ResultCodeSet.Of(numbers.Select(number => (number, number)));
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Fdw.CodeFixes;

/// <summary>The numbers that moved: each old number of a message or named result code and the new number it has (FDW-6097).</summary>
/// <remarks>
/// Why numbers and not identities: the refresh recomputes every member's list from the source, where a message already carries its new number, so
/// what it needs from a move is only which old numbers to look for and which new numbers may replace them. Two messages can share an old number, so
/// one old number can have more than one new number, and one number can be the old number of a row and still be carried by a message that did not
/// move.
/// </remarks>
public sealed class ResultCodeMoves
{
    private readonly Dictionary<int, List<int>> _news = [];

    /// <summary>Initializes a new instance of the <see cref="ResultCodeMoves"/> class.</summary>
    /// <param name="rows">The moves, each an old number and its new number.</param>
    /// <exception cref="ArgumentException">A number is not positive, a row moves a number to itself, or a row is given twice.</exception>
    public ResultCodeMoves(IEnumerable<(int Old, int New)> rows)
    {
        var seen = new HashSet<(int Old, int New)>();
        foreach (var (old, moved) in rows)
        {
            if (old <= 0 || moved <= 0)
            {
                throw new ArgumentException("A move needs two positive numbers, and " + Text(old) + " to " + Text(moved) + " is not one.", nameof(rows));
            }

            if (old == moved)
            {
                throw new ArgumentException("The move " + Text(old) + " to itself moves nothing.", nameof(rows));
            }

            if (!seen.Add((old, moved)))
            {
                throw new ArgumentException("The move " + Text(old) + " to " + Text(moved) + " is given twice.", nameof(rows));
            }

            if (!_news.TryGetValue(old, out var list))
            {
                _news[old] = list = [];
            }

            list.Add(moved);
        }

        foreach (var list in _news.Values)
        {
            list.Sort();
        }
    }

    /// <summary>Gets every old number, in ascending order.</summary>
    public IReadOnlyList<int> OldNumbers => [.. _news.Keys.OrderBy(old => old)];

    /// <summary>Whether <paramref name="old"/> is the old number of a row.</summary>
    /// <param name="old">The number.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool IsMoved(int old) => _news.ContainsKey(old);

    /// <summary>The new numbers of the rows whose old number is <paramref name="old"/>, in ascending order; none for a number that did not move.</summary>
    /// <param name="old">The old number.</param>
    /// <returns>The new numbers.</returns>
    public IReadOnlyList<int> NewNumbersOf(int old) => _news.TryGetValue(old, out var list) ? list : [];

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
}

using System.Collections.Generic;
using System.Globalization;

namespace Fdw.CodeFixes;

/// <summary>
/// A set of result codes the fix reads from a diagnostic property and writes into an attribute: single codes and ranges, sorted and
/// merged (FDW-5478).
/// </summary>
internal sealed class ResultCodeRanges
{
    private static readonly char[] Separators = [';'];

    private readonly List<(int First, int Last)> _ranges;

    private ResultCodeRanges(List<(int First, int Last)> ranges)
    {
        _ranges = ranges;
    }

    /// <summary>Gets the set that holds no code.</summary>
    public static ResultCodeRanges Empty { get; } = new([]);

    /// <summary>Gets a value indicating whether the set holds no code.</summary>
    public bool IsEmpty => _ranges.Count == 0;

    /// <summary>Gets the codes that stand alone, in ascending order.</summary>
    public List<int> Singles
    {
        get
        {
            var singles = new List<int>();
            foreach (var range in _ranges)
            {
                if (range.First == range.Last)
                {
                    singles.Add(range.First);
                }
            }

            return singles;
        }
    }

    /// <summary>Gets the ranges of more than one code, in ascending order.</summary>
    public List<(int First, int Last)> Spans
    {
        get
        {
            var spans = new List<(int First, int Last)>();
            foreach (var range in _ranges)
            {
                if (range.First != range.Last)
                {
                    spans.Add(range);
                }
            }

            return spans;
        }
    }

    /// <summary>
    /// Reads the text the analyzers write, <c>21001;22001-22999</c>. <see langword="null"/> when it is not that text: the fix then
    /// makes no edit that needs it, and writes nothing it could not read.
    /// </summary>
    public static ResultCodeRanges? Parse(string? text)
    {
        if (text is null)
        {
            return null;
        }

        var ranges = new List<(int First, int Last)>();
        foreach (var part in text.Split(Separators, System.StringSplitOptions.RemoveEmptyEntries))
        {
            var bounds = part.Split('-');
            if (bounds.Length is < 1 or > 2 ||
                !int.TryParse(bounds[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var first) ||
                !int.TryParse(bounds[bounds.Length - 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var last) ||
                last < first)
            {
                return null;
            }

            ranges.Add((first, last));
        }

        return Normalize(ranges);
    }

    /// <summary>Gets the set of this one and <paramref name="other"/>.</summary>
    public ResultCodeRanges Union(ResultCodeRanges other)
    {
        var all = new List<(int First, int Last)>(_ranges);
        all.AddRange(other._ranges);
        return Normalize(all);
    }

    private static ResultCodeRanges Normalize(List<(int First, int Last)> ranges)
    {
        ranges.Sort(static (left, right) => left.First.CompareTo(right.First));
        var merged = new List<(int First, int Last)>();
        foreach (var range in ranges)
        {
            if (merged.Count > 0 && (long)range.First <= (long)merged[merged.Count - 1].Last + 1)
            {
                var previous = merged[merged.Count - 1];
                merged[merged.Count - 1] = (previous.First, System.Math.Max(previous.Last, range.Last));
            }
            else
            {
                merged.Add(range);
            }
        }

        return new ResultCodeRanges(merged);
    }
}

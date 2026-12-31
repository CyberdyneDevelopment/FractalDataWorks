using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Fdw.Analyzers;

/// <summary>
/// A set of result codes held as sorted, non-touching ranges: the codes a method declares it can return, the codes a collection's
/// options handle, and what a returned expression can carry (FDW-5476).
/// </summary>
internal sealed class ResultCodeSet
{
    private readonly List<CodeRange> _ranges;

    private ResultCodeSet(List<CodeRange> ranges)
    {
        _ranges = ranges;
    }

    /// <summary>Gets the set that holds no code: what a success carries.</summary>
    public static ResultCodeSet Empty { get; } = new([]);

    /// <summary>Gets a value indicating whether the set holds no code.</summary>
    public bool IsEmpty => _ranges.Count == 0;

    /// <summary>Builds a set from inclusive ranges; a range whose last is below its first holds nothing.</summary>
    public static ResultCodeSet Of(IEnumerable<(int First, int Last)> ranges)
    {
        var sorted = new List<CodeRange>();
        foreach (var (first, last) in ranges)
        {
            if (last >= first)
            {
                sorted.Add(new CodeRange(first, last));
            }
        }

        sorted.Sort(static (left, right) => left.First.CompareTo(right.First));

        var merged = new List<CodeRange>();
        foreach (var range in sorted)
        {
            if (merged.Count > 0 && (long)range.First <= (long)merged[merged.Count - 1].Last + 1)
            {
                var previous = merged[merged.Count - 1];
                merged[merged.Count - 1] = new CodeRange(previous.First, System.Math.Max(previous.Last, range.Last));
            }
            else
            {
                merged.Add(range);
            }
        }

        return new ResultCodeSet(merged);
    }

    /// <summary>Builds the set of one range.</summary>
    public static ResultCodeSet Of(int first, int last) => Of([(first, last)]);

    /// <summary>Gets the set of this one and <paramref name="other"/>.</summary>
    public ResultCodeSet Union(ResultCodeSet other)
    {
        var all = new List<(int First, int Last)>();
        foreach (var range in _ranges)
        {
            all.Add((range.First, range.Last));
        }

        foreach (var range in other._ranges)
        {
            all.Add((range.First, range.Last));
        }

        return Of(all);
    }

    /// <summary>Gets the codes that are in both this set and <paramref name="other"/>: the bands two contracts have in common.</summary>
    public ResultCodeSet Intersect(ResultCodeSet other)
    {
        var common = new List<(int First, int Last)>();
        foreach (var left in _ranges)
        {
            foreach (var right in other._ranges)
            {
                var first = System.Math.Max(left.First, right.First);
                var last = System.Math.Min(left.Last, right.Last);
                if (first <= last)
                {
                    common.Add((first, last));
                }
            }
        }

        return Of(common);
    }

    /// <summary>
    /// Gets the whole failure bands this set reaches, as a set: each code belongs to the band of its ten thousand (21001 is band 2, 20000 to
    /// 29999), a range to every band it touches, and <paramref name="alwaysBand"/> is added whether or not the set reaches it (FDW-5806).
    /// </summary>
    /// <param name="alwaysBand">The band every contract declares: an unexpected failure can happen in any implementation.</param>
    /// <returns>The bands, merged where they touch.</returns>
    public ResultCodeSet Bands(int alwaysBand)
    {
        const int BandSize = 10000;
        var bands = new List<(int First, int Last)> { (alwaysBand * BandSize, (alwaysBand * BandSize) + BandSize - 1) };
        foreach (var range in _ranges)
        {
            for (var band = range.First / BandSize; band <= range.Last / BandSize; band++)
            {
                bands.Add((band * BandSize, (band * BandSize) + BandSize - 1));
            }
        }

        return Of(bands);
    }

    /// <summary>Gets the codes of this set from <paramref name="first"/> up, as a set.</summary>
    public ResultCodeSet From(int first)
    {
        var kept = new List<(int First, int Last)>();
        foreach (var range in _ranges)
        {
            if (range.Last >= first)
            {
                kept.Add((System.Math.Max(range.First, first), range.Last));
            }
        }

        return Of(kept);
    }

    /// <summary>Whether every code of <paramref name="other"/> is in this set.</summary>
    public bool Covers(ResultCodeSet other) => Missing(other).IsEmpty;

    /// <summary>Whether <paramref name="code"/> is in this set.</summary>
    public bool Contains(int code) => Covers(Of(code, code));

    /// <summary>Gets the codes of <paramref name="other"/> that are not in this set.</summary>
    public ResultCodeSet Missing(ResultCodeSet other)
    {
        var missing = new List<(int First, int Last)>();
        foreach (var wanted in other._ranges)
        {
            long next = wanted.First;
            foreach (var have in _ranges)
            {
                if (have.Last < next)
                {
                    continue;
                }

                if (have.First > wanted.Last)
                {
                    break;
                }

                if (have.First > next)
                {
                    missing.Add(((int)next, have.First - 1));
                }

                next = (long)have.Last + 1;
                if (next > wanted.Last)
                {
                    break;
                }
            }

            if (next <= wanted.Last)
            {
                missing.Add(((int)next, wanted.Last));
            }
        }

        return Of(missing);
    }

    /// <summary>
    /// Writes the set for a diagnostic property: single codes and ranges in ascending order, joined by <c>;</c>, a range as
    /// <c>first-last</c> (<c>21001;22001-22999</c>); the empty string for an empty set. The code fix reads it back.
    /// </summary>
    public string ToText()
    {
        var parts = new List<string>();
        foreach (var range in _ranges)
        {
            parts.Add(range.First == range.Last
                ? range.First.ToString(CultureInfo.InvariantCulture)
                : range.First.ToString(CultureInfo.InvariantCulture) + "-" + range.Last.ToString(CultureInfo.InvariantCulture));
        }

        return string.Join(";", parts);
    }

    /// <summary>Writes the set as single codes and ranges, for a message.</summary>
    public override string ToString()
    {
        if (_ranges.Count == 0)
        {
            return "no code";
        }

        var parts = new List<string>();
        foreach (var range in _ranges)
        {
            parts.Add(range.First == range.Last
                ? range.First.ToString(CultureInfo.InvariantCulture)
                : range.First.ToString(CultureInfo.InvariantCulture) + "-" + range.Last.ToString(CultureInfo.InvariantCulture));
        }

        return string.Join(", ", parts);
    }

    [StructLayout(LayoutKind.Auto)]
    private readonly struct CodeRange
    {
        public CodeRange(int first, int last)
        {
            First = first;
            Last = last;
        }

        public int First { get; }

        public int Last { get; }
    }
}

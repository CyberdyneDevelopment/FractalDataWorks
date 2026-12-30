using System;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// Generates a best-effort string matching a regular expression — literals, character classes
/// (<c>[abc]</c>, <c>[a-z]</c>, <c>\d</c>, <c>\w</c>, <c>\s</c>) and basic quantifiers
/// (<c>*</c>, <c>+</c>, <c>?</c>, <c>{n}</c>, <c>{n,m}</c>). Does not implement the full regex
/// grammar — no lookaround, backreferences, alternation groups or anchors — matching
/// RegexPatternStandInStrategyOption's own published limitation.
/// </summary>
internal static class RegexPatternGenerator
{
    /// <summary>Generates one string honouring as much of <paramref name="pattern"/> as this generator supports.</summary>
    [SuppressMessage("Security", "SCS0005:Weak random number generator", Justification = "Generates sample/preview data, not security-sensitive")]
    public static string Generate(string pattern, Random random)
    {
        var result = new StringBuilder();
        var i = 0;
        while (i < pattern.Length)
        {
            var (chars, consumed) = ReadAtom(pattern, i, random);
            i += consumed;

            var (min, max, quantifierConsumed) = ReadQuantifier(pattern, i);
            i += quantifierConsumed;

            var repeat = min == max ? min : random.Next(min, max + 1);
            for (var r = 0; r < repeat; r++)
            {
                result.Append(chars(random));
            }
        }

        return result.ToString();
    }

    /// <summary>Reads one atom (a literal, an escape, or a bracket class) and returns a character generator for it.</summary>
    [SuppressMessage("Security", "SCS0005:Weak random number generator", Justification = "Generates sample/preview data, not security-sensitive")]
    private static (Func<Random, char> Generator, int Consumed) ReadAtom(string pattern, int index, Random random)
    {
        var c = pattern[index];

        if (c == '\\' && index + 1 < pattern.Length)
        {
            var escaped = pattern[index + 1];
            var escapeClass = RegexEscapeClasses.BySymbol(escaped);
            return (ReferenceEquals(escapeClass, RegexEscapeClasses.NotFound) ? (Func<Random, char>)(_ => escaped) : escapeClass.Pick, 2);
        }

        if (c == '[')
        {
            var found = pattern.AsSpan(index + 1).IndexOf(']');
            if (found >= 0)
            {
                var close = index + 1 + found;
                var classBody = pattern[(index + 1)..close];
                return (r => RandomFromClass(classBody, r), close - index + 1);
            }
        }

        if (c == '.')
        {
            return (r => RandomFrom(r, "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789"), 1);
        }

        return (_ => c, 1);
    }

    /// <summary>Reads a trailing quantifier (*, +, ?, {n}, {n,m}); where none follows the atom, it repeats exactly once.</summary>
    private static (int Min, int Max, int Consumed) ReadQuantifier(string pattern, int index)
    {
        if (index >= pattern.Length) return (1, 1, 0);

        var quantifier = RegexQuantifiers.BySymbol(pattern[index]);
        return ReferenceEquals(quantifier, RegexQuantifiers.NotFound) ? (1, 1, 0) : quantifier.Read(pattern, index);
    }

    [SuppressMessage("Security", "SCS0005:Weak random number generator", Justification = "Generates sample/preview data, not security-sensitive")]
    private static char RandomFrom(Random random, string pool) => pool[random.Next(pool.Length)];

    private static char RandomFromClass(string classBody, Random random)
    {
        var expanded = new StringBuilder();
        var i = 0;
        while (i < classBody.Length)
        {
            if (i + 2 < classBody.Length && classBody[i + 1] == '-')
            {
                for (var c = classBody[i]; c <= classBody[i + 2]; c++) expanded.Append(c);
                i += 3;
            }
            else
            {
                expanded.Append(classBody[i]);
                i++;
            }
        }

        return expanded.Length == 0 ? '?' : RandomFrom(random, expanded.ToString());
    }
}

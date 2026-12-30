using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Unicode;

namespace Fdw.ResultCodeReport;

/// <summary>The checks of a changed file against the file on disk, made before anything is written (FDW-5794).</summary>
public static class WriteChecks
{
    private const string ResultsUsing = "using Fdw.Results;";

    /// <summary>Why a file's new text may not be written; empty when it may.</summary>
    /// <param name="path">The file.</param>
    /// <param name="original">The bytes on disk.</param>
    /// <param name="changed">The new text.</param>
    /// <returns>The refusals.</returns>
    public static IReadOnlyList<string> Refusals(string path, byte[] original, string changed)
    {
        if (!TryDecode(original, out _, out var before))
        {
            return [path + ": the file is not UTF-8, and the runner writes UTF-8 only"];
        }

        var refusals = new List<string>();
        var kept = Without(before);
        var now = Without(changed);
        if (!kept.SequenceEqual(now, StringComparer.Ordinal))
        {
            refusals.Add(path + ": a line other than an attribute line or the Fdw.Results using changed (" + FirstDifference(kept, now) + ")");
        }

        if (before.Contains('\r', StringComparison.Ordinal) != changed.Contains('\r', StringComparison.Ordinal) ||
            BareLineFeeds(before) > 0 != BareLineFeeds(changed) > 0)
        {
            refusals.Add(path + ": the line endings of the file changed");
        }

        return refusals;
    }

    /// <summary>The bytes of a text in the encoding the file had.</summary>
    /// <param name="original">The bytes on disk.</param>
    /// <param name="changed">The new text.</param>
    /// <returns>The bytes, with the byte order mark the file had and none if it had none.</returns>
    public static byte[] Encode(byte[] original, string changed)
    {
        _ = TryDecode(original, out var bom, out _);
        return [.. bom ? Encoding.UTF8.GetPreamble() : [], .. new UTF8Encoding(false).GetBytes(changed)];
    }

    private static bool TryDecode(byte[] bytes, out bool bom, out string text)
    {
        bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        var body = new ReadOnlySpan<byte>(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));

        // Why a check and not a catch: invalid UTF-8 is a known answer, not an exception to observe.
        if (!Utf8.IsValid(body))
        {
            text = string.Empty;
            return false;
        }

        text = Encoding.UTF8.GetString(body);
        return true;
    }

    // The lines that stay when the attribute lines and the one using the edits may add are taken away: what is left must be the same
    // before and after, line ending included.
    private static List<string> Without(string text) =>
        [.. text.Split('\n').Where(line => !IsAttributeLine(line) && !string.Equals(line.TrimEnd('\r'), ResultsUsing, StringComparison.Ordinal))];

    // Why the bare form too: a method that can only succeed has an empty list, and the fix writes it as [ReturnsResultCodes] with no
    // argument list (the first whole-solution run refused 273 files for it). The declaration that names parameters is one more line the
    // fix writes (FDW-5881).
    private static bool IsAttributeLine(string line)
    {
        var trimmed = line.Trim();
        if (trimmed is not [.., ']'])
        {
            return false;
        }

        return trimmed.StartsWith("[ReturnsResultCodes]", StringComparison.Ordinal) ||
               trimmed.StartsWith("[ReturnsResultCodes(", StringComparison.Ordinal) ||
               trimmed.StartsWith("[ReturnsResultCodeRange(", StringComparison.Ordinal) ||
               trimmed.StartsWith("[ReturnsCodesOfArgument(", StringComparison.Ordinal);
    }

    // Why the first difference is named: a refusal that only says a line changed leaves the person to find which one.
    private static string FirstDifference(List<string> before, List<string> after)
    {
        for (var index = 0; index < Math.Min(before.Count, after.Count); index++)
        {
            if (!string.Equals(before[index], after[index], StringComparison.Ordinal))
            {
                return "first difference, kept lines: before '" + Shown(before[index]) + "', after '" + Shown(after[index]) + "'";
            }
        }

        return before.Count + " kept lines before, " + after.Count + " after";
    }

    private static string Shown(string line)
    {
        var text = line.Replace("\r", "\\r", StringComparison.Ordinal);
        return text.Length > 100 ? text[..100] + "..." : text;
    }

    private static int BareLineFeeds(string text)
    {
        var count = 0;
        for (var index = 0; index < text.Length; index++)
        {
            if (text[index] == '\n' && (index == 0 || text[index - 1] != '\r'))
            {
                count++;
            }
        }

        return count;
    }
}

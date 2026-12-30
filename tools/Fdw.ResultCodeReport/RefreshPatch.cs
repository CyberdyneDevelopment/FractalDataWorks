using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Fdw.ResultCodeReport;

/// <summary>The patch of a refresh (FDW-6097): the lines that change, as a unified diff <c>git apply</c> takes from the root of the repository.</summary>
/// <remarks>
/// Why a patch at all: a run that refuses writes no source file, and a person who reads the report may still want exactly the lines it would have
/// changed. The refresh only replaces the argument list of an existing line, so every changed file has as many lines after as before; a file where
/// that is not so is refused, because the diff below pairs lines by position.
/// </remarks>
internal static class RefreshPatch
{
    private const int Context = 3;

    /// <summary>Makes the patch of the files.</summary>
    /// <param name="files">Each changed file with its text before and after.</param>
    /// <returns>The patch, empty when no line changed; or the reason it cannot be made.</returns>
    public static (string? Patch, string? Refusal) Make(List<(string Path, string Before, string After)> files)
    {
        var patch = new StringBuilder();
        foreach (var (path, before, after) in files.OrderBy(file => file.Path, StringComparer.Ordinal))
        {
            var (old, current) = (Lines(before), Lines(after));
            if (old.Count != current.Count)
            {
                return (null, path + ": the refresh changed the number of lines (" + old.Count.ToString(CultureInfo.InvariantCulture) + " before, " + current.Count.ToString(CultureInfo.InvariantCulture) + " after), which a patch of paired lines cannot hold");
            }

            var changed = Enumerable.Range(0, old.Count).Where(index => !string.Equals(old[index], current[index], StringComparison.Ordinal)).ToList();
            if (changed.Count == 0)
            {
                continue;
            }

            var name = RepositoryPath(path);
            patch.Append("--- a/").Append(name).Append('\n').Append("+++ b/").Append(name).Append('\n');
            foreach (var hunk in Hunks(changed, old.Count))
            {
                Hunk(patch, old, current, hunk, before is [.., '\n']);
            }
        }

        return (patch.ToString(), null);
    }

    // The lines of a text, each with its own line ending kept except the line feed; a text that ends with a line feed has no last empty line.
    private static List<string> Lines(string text)
    {
        var lines = text.Split('\n').ToList();
        if (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }

    // Changed lines that lie within two contexts of each other share one hunk.
    private static List<(int First, int Last)> Hunks(List<int> changed, int count)
    {
        var hunks = new List<(int First, int Last)>();
        var first = changed[0];
        var last = changed[0];
        foreach (var index in changed.Skip(1))
        {
            if (index - last > 2 * Context)
            {
                hunks.Add((Math.Max(0, first - Context), Math.Min(count - 1, last + Context)));
                first = index;
            }

            last = index;
        }

        hunks.Add((Math.Max(0, first - Context), Math.Min(count - 1, last + Context)));
        return hunks;
    }

    private static void Hunk(StringBuilder patch, List<string> old, List<string> current, (int First, int Last) hunk, bool endsWithNewline)
    {
        var length = (hunk.Last - hunk.First + 1).ToString(CultureInfo.InvariantCulture);
        var start = (hunk.First + 1).ToString(CultureInfo.InvariantCulture);
        patch.Append("@@ -").Append(start).Append(',').Append(length).Append(" +").Append(start).Append(',').Append(length).Append(" @@\n");
        var index = hunk.First;
        while (index <= hunk.Last)
        {
            if (string.Equals(old[index], current[index], StringComparison.Ordinal))
            {
                patch.Append(' ').Append(old[index]).Append('\n');
                index++;
                continue;
            }

            var end = index;
            while (end <= hunk.Last && !string.Equals(old[end], current[end], StringComparison.Ordinal))
            {
                end++;
            }

            for (var removed = index; removed < end; removed++)
            {
                patch.Append('-').Append(old[removed]).Append('\n');
            }

            for (var added = index; added < end; added++)
            {
                patch.Append('+').Append(current[added]).Append('\n');
            }

            index = end;
        }

        if (!endsWithNewline && hunk.Last == old.Count - 1)
        {
            patch.Append("\\ No newline at end of file\n");
        }
    }

    // Why the nearest .git: the patch is applied from the root of the repository, and a worktree holds a .git file where a clone holds a folder.
    private static string RepositoryPath(string path)
    {
        var full = Path.GetFullPath(path);
        for (var folder = Path.GetDirectoryName(full); folder is not null; folder = Path.GetDirectoryName(folder))
        {
            if (Directory.Exists(Path.Combine(folder, ".git")) || File.Exists(Path.Combine(folder, ".git")))
            {
                return Path.GetRelativePath(folder, full).Replace('\\', '/');
            }
        }

        return full.TrimStart(Path.DirectorySeparatorChar).Replace('\\', '/');
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Fdw.ResultCodeReport;

/// <summary>The arguments of <c>fix refresh</c> (FDW-6097): every choice is one the caller states, and none has a default.</summary>
public sealed class RefreshArguments
{
    private const string MovesName = "--moves";
    private const string TargetName = "--target";
    private const string IncludeName = "--include";
    private const string ParallelName = "--parallel";
    private const string JsonName = "--json";
    private const string PatchName = "--patch";

    private static readonly string[] Names = [MovesName, TargetName, IncludeName, ParallelName, JsonName, PatchName];

    private static readonly string[] SingleValued = [MovesName, TargetName, ParallelName, JsonName, PatchName];

    private RefreshArguments(string moves, string target, IReadOnlyList<string> include, int parallel, string json, string patch)
    {
        Moves = moves;
        Target = target;
        Include = include;
        Parallel = parallel;
        Json = json;
        Patch = patch;
    }

    /// <summary>Gets the path of the moves file.</summary>
    public string Moves { get; }

    /// <summary>Gets the solution or project to load.</summary>
    public string Target { get; }

    /// <summary>Gets the folders whose files may change, each as a full path ending in a directory separator.</summary>
    public IReadOnlyList<string> Include { get; }

    /// <summary>Gets how many projects are analysed at once.</summary>
    public int Parallel { get; }

    /// <summary>Gets the path of the JSON report.</summary>
    public string Json { get; }

    /// <summary>Gets the path of the patch: the lines the run changes, or would have changed when it refuses.</summary>
    public string Patch { get; }

    /// <summary>Reads the arguments after the words <c>fix refresh</c>.</summary>
    /// <param name="args">The arguments.</param>
    /// <returns>The arguments, or the reason they are refused.</returns>
    public static (RefreshArguments? Arguments, string? Refusal) Parse(string[] args)
    {
        var (given, grouping) = FixArguments.Group(args);
        if (given is null)
        {
            return (null, grouping);
        }

        if (given.Keys.FirstOrDefault(name => !Names.Contains(name, StringComparer.Ordinal)) is { } unknown)
        {
            return (null, "the argument " + unknown + " is not one the refresh mode has");
        }

        if (Names.Where(name => !given.TryGetValue(name, out var values) || values.Count == 0).ToList() is { Count: > 0 } missing)
        {
            return (null, "the argument(s) " + string.Join(", ", missing) + " are required and have no default");
        }

        return Validate(given);
    }

    private static (RefreshArguments? Arguments, string? Refusal) Validate(Dictionary<string, List<string>> given)
    {
        if (SingleValued.FirstOrDefault(name => given[name].Count != 1) is { } many)
        {
            return (null, "the argument " + many + " takes one value");
        }

        if (!File.Exists(given[MovesName][0]))
        {
            return (null, "the moves file " + given[MovesName][0] + " is not a file");
        }

        if (!File.Exists(given[TargetName][0]))
        {
            return (null, "the target " + given[TargetName][0] + " is not a file");
        }

        if (given[IncludeName].FirstOrDefault(folder => !Directory.Exists(folder)) is { } absent)
        {
            return (null, "the include folder " + absent + " does not exist");
        }

        if (!int.TryParse(given[ParallelName][0], NumberStyles.None, CultureInfo.InvariantCulture, out var parallel) || parallel < 1)
        {
            return (null, "--parallel is a whole number of one or more");
        }

        var include = given[IncludeName].Select(folder => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar).ToList();
        return (new RefreshArguments(given[MovesName][0], given[TargetName][0], include, parallel, given[JsonName][0], given[PatchName][0]), null);
    }
}

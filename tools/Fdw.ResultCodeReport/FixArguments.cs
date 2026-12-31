using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Fdw.CodeFixes;

namespace Fdw.ResultCodeReport;

/// <summary>The arguments of the <c>fix</c> command (FDW-5794): every choice is one the caller states, and none has a default.</summary>
public sealed class FixArguments
{
    private const string TargetName = "--target";
    private const string IncludeName = "--include";
    private const string RulesName = "--rules";
    private const string ContractMembersName = "--contract-members";
    private const string ParallelName = "--parallel";
    private const string JsonName = "--json";

    private static readonly string[] Names = [TargetName, IncludeName, RulesName, ContractMembersName, ParallelName, JsonName];

    private static readonly string[] SingleValued = [TargetName, ContractMembersName, ParallelName, JsonName];

    // Why only these: their edits write attribute lines, which is what the check before writing proves. FDW064 replaces an expression, so
    // its fix is not run here until the check can say what it changed.
    private static readonly string[] RunnableRules = ["FDW065", "FDW066"];

    private FixArguments(string target, IReadOnlyList<string> include, IReadOnlyList<string> rules, ContractMemberPolicy policy, int parallel, string json)
    {
        Target = target;
        Include = include;
        Rules = rules;
        Policy = policy;
        Parallel = parallel;
        Json = json;
    }

    /// <summary>Gets the solution or project to load.</summary>
    public string Target { get; }

    /// <summary>Gets the folders whose files may change, each as a full path ending in a directory separator.</summary>
    public IReadOnlyList<string> Include { get; }

    /// <summary>Gets the rule ids to run, whatever severity the editorconfig gives them.</summary>
    public IReadOnlyList<string> Rules { get; }

    /// <summary>Gets what to do with a member an outside implementer can implement.</summary>
    public ContractMemberPolicy Policy { get; }

    /// <summary>Gets how many projects are analysed at once.</summary>
    public int Parallel { get; }

    /// <summary>Gets the path of the JSON report.</summary>
    public string Json { get; }

    /// <summary>Reads the arguments after the command word.</summary>
    /// <param name="args">The arguments.</param>
    /// <returns>The arguments, or the reason they are refused.</returns>
    public static (FixArguments? Arguments, string? Refusal) Parse(string[] args)
    {
        var (given, grouping) = Group(args);
        if (given is null)
        {
            return (null, grouping);
        }

        if (given.Keys.FirstOrDefault(name => !Names.Contains(name, StringComparer.Ordinal)) is { } unknown)
        {
            return (null, "the argument " + unknown + " is not one the fix command has");
        }

        if (Names.Where(name => !given.TryGetValue(name, out var values) || values.Count == 0).ToList() is { Count: > 0 } missing)
        {
            return (null, "the argument(s) " + string.Join(", ", missing) + " are required and have no default");
        }

        return Validate(given);
    }

    internal static (Dictionary<string, List<string>>? Given, string? Refusal) Group(string[] args)
    {
        var given = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        List<string>? current = null;
        foreach (var token in args)
        {
            if (token.StartsWith("--", StringComparison.Ordinal))
            {
                if (given.ContainsKey(token))
                {
                    return (null, "the argument " + token + " is given twice");
                }

                current = [];
                given[token] = current;
            }
            else if (current is null)
            {
                return (null, "'" + token + "' is not an argument; each one starts with --");
            }
            else
            {
                current.Add(token);
            }
        }

        return (given, null);
    }

    private static (FixArguments? Arguments, string? Refusal) Validate(Dictionary<string, List<string>> given)
    {
        if (SingleValued.FirstOrDefault(name => given[name].Count != 1) is { } many)
        {
            return (null, "the argument " + many + " takes one value");
        }

        if (!File.Exists(given[TargetName][0]))
        {
            return (null, "the target " + given[TargetName][0] + " is not a file");
        }

        if (given[IncludeName].FirstOrDefault(folder => !Directory.Exists(folder)) is { } absent)
        {
            return (null, "the include folder " + absent + " does not exist");
        }

        return Choices(given);
    }

    private static (FixArguments? Arguments, string? Refusal) Choices(Dictionary<string, List<string>> given)
    {
        if (given[RulesName].FirstOrDefault(rule => !RunnableRules.Contains(rule, StringComparer.Ordinal)) is { } notRunnable)
        {
            return (null, "the rule " + notRunnable + " is not one the runner runs; it runs " + string.Join(", ", RunnableRules));
        }

        if (!int.TryParse(given[ParallelName][0], NumberStyles.None, CultureInfo.InvariantCulture, out var parallel) || parallel < 1)
        {
            return (null, "--parallel is a whole number of one or more");
        }

        var policy = ContractMemberPolicies.ByName(given[ContractMembersName][0]);
        if (policy is null)
        {
            return (null, "--contract-members is write or print");
        }

        var include = given[IncludeName].Select(folder => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar).ToList();
        return (new FixArguments(given[TargetName][0], include, [.. given[RulesName]], policy.Value, parallel, given[JsonName][0]), null);
    }
}

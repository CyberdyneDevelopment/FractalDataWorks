using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.ResultCodeReport;

/// <summary>One run of the fix over a solution; each stage returns the outcome that stops the run, or null to go on (FDW-5794).</summary>
internal sealed class FixSession(Solution solution, FixArguments arguments, Action<string> progress)
{
    private const int MostDescribed = 20;
    private const int MostLines = 6;

    private readonly List<(string Path, byte[] Original, string Text)> _files = [];
    private IReadOnlyList<DiagnosticAnalyzer> _analyzers = [];
    private readonly Solution _loaded = solution;
    private IReadOnlyList<AnalysedProject> _projects = [];
    private int _documents;
    private IReadOnlyList<Diagnostic> _before = [];
    private IReadOnlyList<Diagnostic> _again = [];
    private ResultCodeFixRunResult? _run;
    private readonly List<DocumentId> _changed = [];
    private readonly List<ResultCodeFixMember> _members = [];

    /// <summary>Checks that every project can be relied on, finds the analyzers, forces the rules on and finds what to analyse.</summary>
    /// <returns>The outcome that stops the run; null to go on.</returns>
    public async Task<FixOutcome?> Prepare(CancellationToken cancellationToken)
    {
        var refusals = await WorkspaceReadiness.Refusals(_loaded.Projects, cancellationToken).ConfigureAwait(false);
        if (!refusals.IsEmpty)
        {
            return FixOutcome.Stopped(1, "the set cannot be relied on, so nothing is written. " + string.Join(" ## ", refusals));
        }

        var (analyzers, notReported) = ResultCodeAnalysis.AnalyzersFor(arguments.Rules);
        if (notReported.Count > 0)
        {
            return FixOutcome.Stopped(2, "no analyzer of Fdw.Analyzers reports " + string.Join(", ", notReported));
        }

        _analyzers = analyzers;
        _projects = ResultCodeAnalysis.Scope(_loaded, arguments.Include);
        _documents = _projects.Sum(project => project.Files.Count);
        return _documents == 0
            ? FixOutcome.Stopped(3, "no document of the solution is in the include folders (" + string.Join(", ", arguments.Include) + "), so nothing was analysed")
            : null;
    }

    /// <summary>Analyses the projects and applies the fix in memory, pass after pass, until a pass changes nothing.</summary>
    /// <remarks>
    /// Why more than one pass (FDW-10162): a list already in the source is given to a pass and not worked out by it, and FDW065 can say that it is too
    /// narrow only once the methods it calls have their lists. A pass only adds codes, over a finite set of them, so the passes end.
    /// </remarks>
    /// <returns>The outcome that stops the run; null to go on.</returns>
    public async Task<FixOutcome?> Fix(CancellationToken cancellationToken)
    {
        progress(_documents + " documents in " + _projects.Count + " projects to analyse");
        _before = await Analyse(_loaded, cancellationToken).ConfigureAwait(false);
        _again = _before;
        progress(_before.Count + " diagnostics before the fix");

        var (solved, refusal) = await Solve(_loaded, _before, cancellationToken).ConfigureAwait(false);
        if (solved is null)
        {
            return FixOutcome.Stopped(7, refusal!);
        }

        Keep(solved);
        if (solved.NotInSolution > 0)
        {
            return FixOutcome.Stopped(3, solved.NotInSolution + " diagnostics are in no document of the solution, so the run cannot place them");
        }

        while (_run!.Changed.Count > 0)
        {
            if (await NextPass(cancellationToken).ConfigureAwait(false) is { } stopped)
            {
                return stopped;
            }
        }

        return null;
    }

    // Analyses what the last pass left and applies the fix to it. A pass that finds what the one before it found has fixed nothing, and would for ever.
    private async Task<FixOutcome?> NextPass(CancellationToken cancellationToken)
    {
        progress(_run!.Changed.Count + " files changed; another pass over the changed solution");
        var earlier = Findings(_again);
        _again = await Analyse(_run.Solution, cancellationToken).ConfigureAwait(false);
        var (next, refusal) = await Solve(_run.Solution, _again, cancellationToken).ConfigureAwait(false);
        if (next is null)
        {
            return Refused(7, refusal!);
        }

        if (next.Changed.Count > 0 && earlier.SetEquals(Findings(_again)))
        {
            return await NotSettled(next, cancellationToken).ConfigureAwait(false);
        }

        Keep(next);
        return null;
    }

    // What a pass found, without the line numbers, which the lines a pass adds move. Why the parameters: the message holds a method's name only, so a
    // pass that widens one overload and the next that finds the same of the overload calling it would read as a pass that fixed nothing (FDW-10263).
    private static HashSet<string> Findings(IReadOnlyList<Diagnostic> diagnostics) =>
        [.. diagnostics.Select(diagnostic =>
            diagnostic.Id + " " + diagnostic.Location.GetLineSpan().Path + " " + diagnostic.GetMessage(CultureInfo.InvariantCulture) + ParametersAt(diagnostic.Location))];

    // The parameters of the method a finding is in; empty where it is in none.
    private static string ParametersAt(Location location) =>
        string.Concat(location.SourceTree?.GetRoot().FindNode(location.SourceSpan).AncestorsAndSelf()
            .Select(node => node switch
            {
                BaseMethodDeclarationSyntax method => method.ParameterList,
                LocalFunctionStatementSyntax local => local.ParameterList,
                _ => null,
            })
            .Where(parameters => parameters is not null) ?? []);

    // Why a later pass answers for a member again: it worked out a list the pass before could not, or knows better what stops it.
    private void Keep(ResultCodeFixRunResult pass)
    {
        _run = pass;
        _changed.AddRange(pass.Changed.Where(id => !_changed.Contains(id)));
        foreach (var member in pass.Members)
        {
            var known = _members.FindIndex(earlier =>
                string.Equals(earlier.Name, member.Name, StringComparison.Ordinal) && string.Equals(earlier.FilePath, member.FilePath, StringComparison.Ordinal));
            if (known < 0)
            {
                _members.Add(member);
            }
            else
            {
                _members[known] = member;
            }
        }
    }

    private async Task<FixOutcome> NotSettled(ResultCodeFixRunResult next, CancellationToken cancellationToken)
    {
        var described = new List<string>();
        foreach (var id in next.Changed.Take(MostDescribed))
        {
            described.Add(await Describe(id, next.Solution, cancellationToken).ConfigureAwait(false));
        }

        return Refused(5, "a pass over the changed solution finds what the pass before it found, and changes " + next.Changed.Count + " file(s) again, so nothing is written. " +
            "For each of the first " + described.Count + ", the lines it would add and the diagnostics the pass found in it: " + string.Join(" ## ", described));
    }

    /// <summary>Checks each changed file against the file on disk and the include folders.</summary>
    /// <returns>The outcome that stops the run; null to go on.</returns>
    public async Task<FixOutcome?> Check(CancellationToken cancellationToken)
    {
        var failed = new List<string>();
        foreach (var id in _changed)
        {
            await CheckDocument(id, failed, cancellationToken).ConfigureAwait(false);
        }

        return failed.Count > 0
            ? Refused(4, "a check before writing failed, so nothing is written. " + string.Join(" ## ", failed))
            : null;
    }

    // Why the lines and the diagnostics: a refusal that only names the files leaves the person to guess why a fix that was applied once
    // is not a fixed point; the added lines say what would be written, the diagnostics say which rule asked for it.
    private async Task<string> Describe(DocumentId id, Solution after, CancellationToken cancellationToken)
    {
        var path = _run!.Solution.GetDocument(id)!.FilePath!;
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var line in (await _run.Solution.GetDocument(id)!.GetTextAsync(cancellationToken).ConfigureAwait(false)).ToString().Split('\n'))
        {
            counts[line.TrimEnd('\r')] = counts.GetValueOrDefault(line.TrimEnd('\r')) + 1;
        }

        var added = new List<string>();
        foreach (var line in (await after.GetDocument(id)!.GetTextAsync(cancellationToken).ConfigureAwait(false)).ToString().Split('\n').Select(line => line.TrimEnd('\r')))
        {
            if (counts.GetValueOrDefault(line) > 0)
            {
                counts[line]--;
            }
            else
            {
                added.Add(line.Trim());
            }
        }

        var found = _again
            .Where(diagnostic => string.Equals(diagnostic.Location.SourceTree?.FilePath, path, StringComparison.Ordinal))
            .Select(diagnostic => diagnostic.Id + "@" + (diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1) + " " + diagnostic.GetMessage(CultureInfo.InvariantCulture));
        return path + " :: adds [" + string.Join(" | ", added.Take(MostLines)) + "] :: diagnostics [" + string.Join(" | ", found.Take(MostLines)) + "]";
    }

    /// <summary>Writes the changed files, each through a temporary file and a move.</summary>
    /// <returns>The outcome: the report, or the file that could not be written.</returns>
    public async Task<FixOutcome> Write(CancellationToken cancellationToken)
    {
        foreach (var (path, original, text) in _files)
        {
            try
            {
                var temporary = path + ".fdw-fix";
                await File.WriteAllBytesAsync(temporary, WriteChecks.Encode(original, text), cancellationToken).ConfigureAwait(false);
                File.Move(temporary, path, true);
            }
            catch (IOException exception)
            {
                return FixOutcome.Stopped(6, "the file " + path + " could not be written: " + exception.Message);
            }
        }

        return new FixOutcome(0, null, Report(null, true));
    }

    // Why a refusal and not an exception: the solver refuses a member it cannot key and two members that share a key (a multi-target set,
    // FDW-5208), and the run says so with an exit code and the reason like every other stop.
    private async Task<(ResultCodeFixRunResult? Result, string? Refusal)> Solve(Solution from, IReadOnlyList<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        try
        {
            return (await ResultCodeFixRun.ApplyAsync(from, diagnostics, arguments.Policy, cancellationToken).ConfigureAwait(false), null);
        }
        catch (InvalidOperationException exception)
        {
            return (null, exception.Message);
        }
    }

    private Task<IReadOnlyList<Diagnostic>> Analyse(Solution from, CancellationToken cancellationToken) =>
        ResultCodeAnalysis.Run(from, _projects, _analyzers, arguments.Rules, arguments.Parallel, progress, cancellationToken);

    private async Task CheckDocument(DocumentId id, List<string> failed, CancellationToken cancellationToken)
    {
        var document = _run!.Solution.GetDocument(id)!;
        var path = document.FilePath!;
        if (!ResultCodeAnalysis.IsIncluded(path, arguments.Include))
        {
            failed.Add(path + ": the file is outside the include folders");
            return;
        }

        var text = (await document.GetTextAsync(cancellationToken).ConfigureAwait(false)).ToString();
        var original = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        failed.AddRange(WriteChecks.Refusals(path, original, text));
        _files.Add((path, original, text));
    }

    // Why a refusal after the fix has run still carries the report: the members, each with what blocked it in the first solve, are what
    // a person reads to find why a pass stopped; nothing is written, and the exit code says so.
    private FixOutcome Refused(int exitCode, string refusal) => new(exitCode, refusal, Report(refusal, false));

    private FixReport Report(string? refusal, bool written) => new()
    {
        Refusal = refusal,
        Written = written,
        Target = arguments.Target,
        Include = arguments.Include,
        Rules = arguments.Rules,
        ContractMembers = ContractMemberPolicies.NameOf(arguments.Policy),
        ProjectsAnalysed = _projects.Count,
        DocumentsAnalysed = _documents,
        Residual = [.. _again.Where(diagnostic => !string.Equals(diagnostic.Id, "FDW066", StringComparison.Ordinal)).Select(Line)],
        Before = Counts(_before),
        After = Counts(_again),
        ChangedFiles = [.. _files.Select(file => file.Path).Order(StringComparer.Ordinal)],
        Members = _members,
    };

    private static string Line(Diagnostic diagnostic) =>
        diagnostic.Id + " " + diagnostic.Location.GetLineSpan().Path + ":" + (diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1) + " " + diagnostic.GetMessage(CultureInfo.InvariantCulture);

    private Dictionary<string, IReadOnlyDictionary<string, int>> Counts(IReadOnlyList<Diagnostic> diagnostics) =>
        arguments.Rules.ToDictionary(
            rule => rule,
            rule => (IReadOnlyDictionary<string, int>)diagnostics
                .Where(diagnostic => string.Equals(diagnostic.Id, rule, StringComparison.Ordinal))
                .GroupBy(diagnostic => FixRun.DomainOf(diagnostic.Location.SourceTree?.FilePath), StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal),
            StringComparer.Ordinal);
}

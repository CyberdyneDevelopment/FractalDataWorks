using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.ResultCodeReport;

/// <summary>One run of the refresh over a solution; each stage returns the outcome that stops the run, or null to go on (FDW-6097).</summary>
internal sealed class RefreshSession(Solution solution, RefreshArguments arguments, MovesFile moves, Action<string> progress)
{
    private const string Rule = "FDW065";

    private readonly List<(string Path, byte[] Original, string Text)> _files = [];
    private readonly Solution _loaded = solution;
    private IReadOnlyList<DiagnosticAnalyzer> _analyzers = [];
    private IReadOnlyList<AnalysedProject> _projects = [];
    private int _documents;
    private List<RefreshFinding> _before = [];
    private List<RefreshFinding> _after = [];
    private ResultCodeRefreshRunResult? _run;
    private List<RefreshRowReport> _rows = [];
    private string _patch = string.Empty;

    /// <summary>Checks that every project can be relied on, finds the rule of the proof and what to analyse, and counts its findings on the loaded solution.</summary>
    /// <returns>The outcome that stops the run; null to go on.</returns>
    public async Task<RefreshOutcome?> Prepare(CancellationToken cancellationToken)
    {
        var refusals = await WorkspaceReadiness.Refusals(_loaded.Projects, cancellationToken).ConfigureAwait(false);
        if (!refusals.IsEmpty)
        {
            return RefreshOutcome.Stopped(1, "the set cannot be relied on, so nothing is written. " + string.Join(" ## ", refusals));
        }

        var (analyzers, notReported) = ResultCodeAnalysis.AnalyzersFor([Rule]);
        if (notReported.Count > 0)
        {
            return RefreshOutcome.Stopped(2, "no analyzer of Fdw.Analyzers reports " + string.Join(", ", notReported));
        }

        _analyzers = analyzers;
        _projects = ResultCodeAnalysis.Scope(_loaded, arguments.Include);
        _documents = _projects.Sum(project => project.Files.Count);
        if (_documents == 0)
        {
            return RefreshOutcome.Stopped(3, "no document of the solution is in the include folders (" + string.Join(", ", arguments.Include) + "), so nothing was analysed");
        }

        progress(_documents.ToString(CultureInfo.InvariantCulture) + " documents in " + _projects.Count.ToString(CultureInfo.InvariantCulture) + " projects to analyse");
        _before = await Findings(_loaded, cancellationToken).ConfigureAwait(false);
        progress(_before.Count.ToString(CultureInfo.InvariantCulture) + " findings of " + Rule + " before the refresh");
        return null;
    }

    /// <summary>Refreshes the lists in memory, finds each row in the source and makes the patch.</summary>
    /// <returns>The outcome that stops the run; null to go on.</returns>
    public async Task<RefreshOutcome?> Refresh(CancellationToken cancellationToken)
    {
        try
        {
            _run = await ResultCodeRefreshRun.ApplyAsync(_loaded, Moves(), Included, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException exception)
        {
            return RefreshOutcome.Stopped(7, exception.Message);
        }

        var rows = new List<(MoveRow Row, RefreshRowState State, List<string> Candidates)>();
        foreach (var row in moves.Rows)
        {
            var (state, candidates) = await RefreshRowResolver.Resolve(_loaded, row, cancellationToken).ConfigureAwait(false);
            rows.Add((row, state, candidates));
        }

        _rows = RefreshRowCounts.Of(rows, _run.Members);
        progress(_run.Changed.Count.ToString(CultureInfo.InvariantCulture) + " files change; " + _run.Members.Count.ToString(CultureInfo.InvariantCulture) + " members name a moved number");
        return await MakePatch(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Checks each changed file against the file on disk and the include folders.</summary>
    /// <returns>The outcome that stops the run; null to go on.</returns>
    public async Task<RefreshOutcome?> Check(CancellationToken cancellationToken)
    {
        var failed = new List<string>();
        foreach (var id in _run!.Changed)
        {
            var path = _run.Solution.GetDocument(id)!.FilePath!;
            var text = (await _run.Solution.GetDocument(id)!.GetTextAsync(cancellationToken).ConfigureAwait(false)).ToString();
            var original = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            failed.AddRange(WriteChecks.Refusals(path, original, text));
            _files.Add((path, original, text));
        }

        return failed.Count > 0 ? Refused(4, "a check before writing failed, so nothing is written. " + string.Join(" ## ", failed)) : null;
    }

    /// <summary>Refreshes the changed solution again, which must change nothing.</summary>
    /// <returns>The outcome that stops the run; null to go on.</returns>
    public async Task<RefreshOutcome?> SecondPass(CancellationToken cancellationToken)
    {
        progress(_files.Count.ToString(CultureInfo.InvariantCulture) + " files change; second pass over the refreshed solution");
        try
        {
            var second = await ResultCodeRefreshRun.ApplyAsync(_run!.Solution, Moves(), Included, cancellationToken).ConfigureAwait(false);
            return second.Changed.Count > 0
                ? Refused(5, "the second pass over the refreshed solution changes " + second.Changed.Count.ToString(CultureInfo.InvariantCulture) + " more file(s), so nothing is written")
                : null;
        }
        catch (InvalidOperationException exception)
        {
            return Refused(7, exception.Message);
        }
    }

    /// <summary>Counts the findings of the rule on the refreshed solution and holds them to <see cref="RefreshProof"/>.</summary>
    /// <returns>The outcome that stops the run; null to go on.</returns>
    public async Task<RefreshOutcome?> Proof(CancellationToken cancellationToken)
    {
        _after = await Findings(_run!.Solution, cancellationToken).ConfigureAwait(false);
        var spans = await RefreshSpans.Of(_run.Solution, _run.Members, cancellationToken).ConfigureAwait(false);
        var refusals = RefreshProof.Refusals(_before, _after, spans);
        return refusals.Count > 0 ? Refused(8, "the proof on " + Rule + " failed, so nothing is written. " + string.Join(" ## ", refusals)) : null;
    }

    /// <summary>Writes the changed files, each through a temporary file and a move.</summary>
    /// <returns>The outcome: the report, or the file that could not be written.</returns>
    public async Task<RefreshOutcome> Write(CancellationToken cancellationToken)
    {
        foreach (var (path, original, text) in _files)
        {
            try
            {
                var temporary = path + ".fdw-refresh";
                await File.WriteAllBytesAsync(temporary, WriteChecks.Encode(original, text), cancellationToken).ConfigureAwait(false);
                File.Move(temporary, path, true);
            }
            catch (IOException exception)
            {
                return RefreshOutcome.Stopped(6, "the file " + path + " could not be written: " + exception.Message);
            }
        }

        return new RefreshOutcome(0, null, Report(null, true), _patch);
    }

    // Why distinct: two messages that moved together from one number to one number are two rows and one move.
    private ResultCodeMoves Moves() => new(moves.Rows.Select(row => (row.Old, row.New)).Distinct());

    private bool Included(string? path) => ResultCodeAnalysis.IsIncluded(path, arguments.Include);

    // Why the text of the workspace on both sides: the patch says what the run changes in what it loaded; a file that moved on disk since is the check's refusal.
    private async Task<RefreshOutcome?> MakePatch(CancellationToken cancellationToken)
    {
        var files = new List<(string Path, string Before, string After)>();
        foreach (var id in _run!.Changed)
        {
            var before = (await _loaded.GetDocument(id)!.GetTextAsync(cancellationToken).ConfigureAwait(false)).ToString();
            var after = (await _run.Solution.GetDocument(id)!.GetTextAsync(cancellationToken).ConfigureAwait(false)).ToString();
            files.Add((_run.Solution.GetDocument(id)!.FilePath!, before, after));
        }

        var (patch, refusal) = RefreshPatch.Make(files);
        if (patch is null)
        {
            return Refused(4, "a check before writing failed, so nothing is written. " + refusal);
        }

        _patch = patch;
        return null;
    }

    private async Task<List<RefreshFinding>> Findings(Solution from, CancellationToken cancellationToken)
    {
        var diagnostics = await ResultCodeAnalysis.Run(from, _projects, _analyzers, [Rule], arguments.Parallel, progress, cancellationToken).ConfigureAwait(false);
        return
        [
            .. diagnostics.Select(diagnostic => new RefreshFinding(
                diagnostic.Location.SourceTree?.FilePath ?? string.Empty,
                diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1,
                diagnostic.GetMessage(CultureInfo.InvariantCulture))),
        ];
    }

    // Why a refusal still carries the report and the patch: the members, each with its reason, and the lines the run would have changed are what a
    // person reads to decide; nothing is written, and the exit code says so.
    private RefreshOutcome Refused(int exitCode, string refusal) => new(exitCode, refusal, Report(refusal, false), _patch);

    private RefreshReport Report(string? refusal, bool written) => new()
    {
        Refusal = refusal,
        Written = written,
        Target = arguments.Target,
        Include = arguments.Include,
        Moves = arguments.Moves,
        ProjectsAnalysed = _projects.Count,
        DocumentsAnalysed = _documents,
        Rewritten = _run!.Members.Count(member => member.Outcome == ResultCodeRefreshOutcome.Rewritten),
        LeftForAPerson = _run.Members.Count(member => member.Outcome == ResultCodeRefreshOutcome.LeftForAPerson),
        Unchanged = _run.Members.Count(member => member.Outcome == ResultCodeRefreshOutcome.Unchanged),
        Rows = _rows,
        Members = _run.Members,
        Fdw065Before = ByDomain(_before),
        Fdw065After = ByDomain(_after),
        ChangedFiles = [.. _files.Select(file => file.Path).Order(StringComparer.Ordinal)],
    };

    private static Dictionary<string, int> ByDomain(List<RefreshFinding> findings) =>
        findings.GroupBy(finding => FixRun.DomainOf(finding.File), StringComparer.Ordinal)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
}

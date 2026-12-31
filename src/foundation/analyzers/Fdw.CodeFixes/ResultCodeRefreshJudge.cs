using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Analyzers;
using Microsoft.CodeAnalysis;

namespace Fdw.CodeFixes;

/// <summary>Judges one candidate against what the solver worked out for it (FDW-6097).</summary>
internal static class ResultCodeRefreshJudge
{
    private const string NotANumber = "an argument of its [ReturnsResultCodes] line is not a number (a constant, for example), which the refresh does not rewrite";

    /// <summary>Decides what to do with <paramref name="candidate"/>.</summary>
    /// <param name="solution">The solution.</param>
    /// <param name="candidate">The method.</param>
    /// <param name="solved">What the solver did with each member it loaded, by name and file.</param>
    /// <param name="moves">The moves.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How the member is reported and the lines to rewrite.</returns>
    public static async Task<RefreshJudged> JudgeAsync(
        Solution solution,
        RefreshCandidate candidate,
        Dictionary<string, ResultCodeFixMember> solved,
        ResultCodeMoves moves,
        CancellationToken cancellationToken)
    {
        if (solution.GetDocument(candidate.Document) is not { } document ||
            await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not { } model ||
            model.GetDeclaredSymbol(candidate.Syntax, cancellationToken) is not { } symbol ||
            ResultCodeSymbols.For(model.Compilation) is not { CanDeclare: true } symbols ||
            DeclaredResultCodes.Of(symbol, symbols) is not { } written)
        {
            return Unresolved(candidate, moves);
        }

        var named = candidate.Lines.SelectMany(line => line.Numbers).Where(moves.IsMoved).Distinct().OrderBy(number => number).ToList();
        var name = symbol.ToDisplayString();
        var line = candidate.Syntax.Identifier.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
        ResultCodeRefreshMember Report(string? recomputed, ResultCodeRefreshOutcome outcome, string? reason, string? rewritten) =>
            new(name, document.Project.AssemblyName, candidate.Syntax.SyntaxTree.FilePath, line, written.ToText(), recomputed, outcome, reason, rewritten, named);

        if (!solved.TryGetValue(name + "|" + candidate.Syntax.SyntaxTree.FilePath, out var fixMember))
        {
            return new RefreshJudged(Report(null, ResultCodeRefreshOutcome.LeftForAPerson, "the solver did not load the member, so its list cannot be worked out again", null), []);
        }

        if (!fixMember.Written || fixMember.List is not { } text)
        {
            return new RefreshJudged(Report(null, ResultCodeRefreshOutcome.LeftForAPerson, Blocked(fixMember), null), []);
        }

        var recomputed = ResultCodeRefreshDecision.Parse(text);
        var (outcome, reason) = ResultCodeRefreshDecision.Decide(written, named, recomputed, moves);
        if (outcome != ResultCodeRefreshOutcome.LeftForAPerson && candidate.Lines.Any(candidateLine => !candidateLine.AllNumbers))
        {
            return new RefreshJudged(Report(text, ResultCodeRefreshOutcome.LeftForAPerson, NotANumber, null), []);
        }

        return outcome == ResultCodeRefreshOutcome.Rewritten
            ? new RefreshJudged(Report(text, outcome, null, text), Rewrites(candidate, written, recomputed, moves))
            : new RefreshJudged(Report(text, outcome, reason, null), []);
    }

    // Why a member that cannot be read still appears: it was found by its line, and a finding that vanishes is one nobody can act on.
    private static RefreshJudged Unresolved(RefreshCandidate candidate, ResultCodeMoves moves)
    {
        var numbers = candidate.Lines.SelectMany(line => line.Numbers).ToList();
        return new RefreshJudged(
            new ResultCodeRefreshMember(
                candidate.Syntax.Identifier.Text,
                string.Empty,
                candidate.Syntax.SyntaxTree.FilePath,
                candidate.Syntax.Identifier.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                ResultCodeSet.Of(numbers.Select(number => (number, number))).ToText(),
                null,
                ResultCodeRefreshOutcome.LeftForAPerson,
                "the compiler gives no symbol for it, or the analyzers cannot read the list it declares, so its list cannot be worked out again",
                null,
                [.. numbers.Where(moves.IsMoved).Distinct().OrderBy(number => number)]),
            []);
    }

    private static List<RefreshRewrite> Rewrites(RefreshCandidate candidate, ResultCodeSet written, ResultCodeSet recomputed, ResultCodeMoves moves) =>
        [.. candidate.Lines.Select(line => new RefreshRewrite(line.Syntax, ResultCodeRefreshDecision.Rewrite(line.Numbers, written, recomputed, moves)))];

    // Why the blocker is named: a member that cannot be worked out again is left for a person, and the solver's own words say what stopped it.
    private static string Blocked(ResultCodeFixMember member) =>
        "its list cannot be worked out again (" + member.Blocker + (member.Detail.Count > 0 ? ": " + string.Join("; ", member.Detail) : string.Empty) + ")";
}

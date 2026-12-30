using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;

namespace Fdw.CodeFixes;

/// <summary>
/// The refresh of the result-code fix as one call (FDW-6097): after messages and named result codes are renumbered, bring up to date the exact lists
/// that name an old number.
/// </summary>
/// <remarks>
/// <para>
/// Why a refresh and not the fix: the fix writes the list of a member that has none and never takes a written line back, and a list that names a moved
/// number is written. A hand list cannot be told from a runner-written one, and no marker is added, so the test is not who wrote the list but whether
/// the list is true of the member after the move: the member's list is worked out again from the source, where each message already carries its new
/// number, and the line is rewritten only where <see cref="ResultCodeRefreshDecision"/>'s three tests hold. Every other member whose exact list names a
/// moved number is reported for a person with its written list, its recomputed list and why they differ.
/// </para>
/// <para>
/// Every member looked at is solved with its written list taken away (it counts as declaring nothing), so a caller of a refreshed member reads the
/// refreshed list, and a caller of a member that cannot be worked out cannot be either. A band range is never read as a list to rewrite, and a list
/// that would fall outside the list of the member above it is left for a person, as in the fix: nothing is widened from here.
/// </para>
/// </remarks>
public static class ResultCodeRefreshRun
{
    /// <summary>Refreshes the lists that name a moved number.</summary>
    /// <param name="solution">The solution, whose projects must compile (see the runner's readiness check).</param>
    /// <param name="moves">The moves.</param>
    /// <param name="isIncluded">Whether a file path is one the refresh may look at and change.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The solution with the lines rewritten, the documents that changed, and every member whose list names a moved number.</returns>
    /// <exception cref="InvalidOperationException">The solver refuses: a member has no key, or two projects give one member one key.</exception>
    public static async Task<ResultCodeRefreshRunResult> ApplyAsync(Solution solution, ResultCodeMoves moves, Func<string?, bool> isIncluded, CancellationToken cancellationToken)
    {
        var found = await ResultCodeRefreshDiscovery.FindAsync(solution, moves, isIncluded, cancellationToken).ConfigureAwait(false);
        var members = new List<ResultCodeRefreshMember>(found.Types);
        var rewrites = new Dictionary<DocumentId, List<RefreshRewrite>>();
        if (found.Methods.Count > 0)
        {
            var solved = await ResultCodeSolver.SolveAsync(solution, found.Methods.Select(method => method.Diagnostic), ContractMemberPolicy.Write, cancellationToken, refreshing: true).ConfigureAwait(false);
            var byKey = solved.Members.ToDictionary(member => member.Name + "|" + member.FilePath, StringComparer.Ordinal);
            foreach (var method in found.Methods)
            {
                var judged = await ResultCodeRefreshJudge.JudgeAsync(solution, method, byKey, moves, cancellationToken).ConfigureAwait(false);
                members.Add(judged.Member);
                if (judged.Rewrites.Count > 0)
                {
                    if (!rewrites.TryGetValue(method.Document, out var lines))
                    {
                        rewrites[method.Document] = lines = [];
                    }

                    lines.AddRange(judged.Rewrites);
                }
            }
        }

        var (edited, changed) = await ResultCodeRefreshEdits.ApplyAsync(solution, rewrites, cancellationToken).ConfigureAwait(false);
        return new ResultCodeRefreshRunResult(
            edited,
            changed,
            [.. members.OrderBy(member => member.FilePath, StringComparer.Ordinal).ThenBy(member => member.Line)]);
    }
}

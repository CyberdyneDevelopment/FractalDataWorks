using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;

namespace Fdw.CodeFixes;

/// <summary>
/// The result-code fix as one call: solve the lists of the methods FDW066 reports, edit each method once, and say what was done
/// (FDW-5794).
/// </summary>
/// <remarks>
/// The Fix All of an editor and of dotnet format and the runner of a whole solution (<c>Fdw.ResultCodeReport fix</c>) all come here, so
/// there is one implementation of solving and of editing. The caller states the policy for a contract member; nothing here picks one.
/// The solution handed in is not written to disk by this type: the caller reads the changed documents and decides.
/// </remarks>
public static class ResultCodeFixRun
{
    /// <summary>Solves and applies the fix for the diagnostics.</summary>
    /// <param name="solution">The solution the diagnostics are in; its projects must compile (see the runner's readiness check).</param>
    /// <param name="diagnostics">The result-code diagnostics to fix, FDW064, FDW065 and FDW066, each from a document of the solution.</param>
    /// <param name="policy">What to do with a member that has no body and that an outside implementer can implement.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The solution with the edits made, the documents that changed, and what was done with each method that had no list.</returns>
    public static async Task<ResultCodeFixRunResult> ApplyAsync(
        Solution solution,
        IEnumerable<Diagnostic> diagnostics,
        ContractMemberPolicy policy,
        CancellationToken cancellationToken)
    {
        var byDocument = new Dictionary<DocumentId, List<Diagnostic>>();
        var notInSolution = 0;
        foreach (var diagnostic in diagnostics)
        {
            if (diagnostic.Location.SourceTree is not { } tree || solution.GetDocument(tree) is not { } document)
            {
                notInSolution++;
                continue;
            }

            if (!byDocument.TryGetValue(document.Id, out var list))
            {
                list = [];
                byDocument[document.Id] = list;
            }

            list.Add(diagnostic);
        }

        var worked = await ApplyAsync(solution, byDocument, policy, cancellationToken).ConfigureAwait(false);
        return new ResultCodeFixRunResult(worked.Solution, worked.Changed, worked.Members, notInSolution);
    }

    // The shared core: the diagnostics of each document, the solver over the FDW066 ones, then the editor per document.
    internal static async Task<(Solution Solution, IReadOnlyList<DocumentId> Changed, IReadOnlyList<ResultCodeFixMember> Members)> ApplyAsync(
        Solution solution,
        Dictionary<DocumentId, List<Diagnostic>> byDocument,
        ContractMemberPolicy policy,
        CancellationToken cancellationToken)
    {
        var members = await SolveListsAsync(solution, byDocument, policy, cancellationToken).ConfigureAwait(false);

        var edited = solution;
        var changed = new List<DocumentId>();
        foreach (var pair in byDocument)
        {
            if (edited.GetDocument(pair.Key) is not { } document)
            {
                continue;
            }

            var after = await ResultCodeEdits.ApplyAsync(document, pair.Value, cancellationToken).ConfigureAwait(false);
            if (ReferenceEquals(after, document) ||
                await after.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root)
            {
                continue;
            }

            edited = edited.WithDocumentSyntaxRoot(pair.Key, root);
            changed.Add(pair.Key);
        }

        return (edited, changed, members);
    }

    // Why the diagnostics are replaced and not edited: the editor writes a list from the Carried property of a diagnostic, and the solver
    // gives each method it solved a copy of its diagnostic with the list it worked out as that property (FDW-5766). A diagnostic the
    // solver did not solve stays as the analyzer made it.
    private static async Task<ImmutableArray<ResultCodeFixMember>> SolveListsAsync(
        Solution solution,
        Dictionary<DocumentId, List<Diagnostic>> byDocument,
        ContractMemberPolicy policy,
        CancellationToken cancellationToken)
    {
        var reported = byDocument.Values.SelectMany(list => list).Where(diagnostic => string.Equals(diagnostic.Id, "FDW066", System.StringComparison.Ordinal)).ToList();
        if (reported.Count == 0)
        {
            return [];
        }

        var solved = await ResultCodeSolver.SolveAsync(solution, reported, policy, cancellationToken).ConfigureAwait(false);
        foreach (var list in byDocument.Values)
        {
            // Why the refused ones go: the solver is the authority for a contract member it loaded. The analyzer's own list for it is read from
            // its body alone, which for a member that can be overridden is narrower than its contract (the 17 FDW065 of whole-solution run 4).
            list.RemoveAll(diagnostic => solved.Refused.Contains(diagnostic));
            for (var index = 0; index < list.Count; index++)
            {
                if (solved.Solved.TryGetValue(list[index], out var replacement))
                {
                    list[index] = replacement;
                }
            }
        }

        // Why a second solve for Print: a contract member that is only printed has the list it would have been given, and the report says
        // what it is, so what a person reviewing the proposal reads is what Write would have written.
        return policy == ContractMemberPolicy.Print
            ? await WithProposals(solution, reported, solved.Members, cancellationToken).ConfigureAwait(false)
            : solved.Members;
    }

    private static async Task<ImmutableArray<ResultCodeFixMember>> WithProposals(
        Solution solution,
        List<Diagnostic> reported,
        ImmutableArray<ResultCodeFixMember> printed,
        CancellationToken cancellationToken)
    {
        var proposals = new Dictionary<string, string?>(System.StringComparer.Ordinal);
        foreach (var member in (await ResultCodeSolver.SolveAsync(solution, reported, ContractMemberPolicy.Write, cancellationToken).ConfigureAwait(false)).Members.Where(member => member.Written))
        {
            proposals[member.Name] = member.List;
        }

        return [.. printed.Select(member => member.Blocker == ResultCodeFixBlocker.ContractMemberPrintedOnly && proposals.TryGetValue(member.Name, out var list)
            ? new ResultCodeFixMember(member.Name, member.Kind, member.Project, member.FilePath, list, false, member.Implementations, member.OutsideImplementerPossible, member.Blocker, member.Detail, member.EvidenceKnown, member.EvidenceTotal, member.BandsSoFar, member.Sites, member.Forwarders, member.EvidenceOutside, member.TypeShape)
            : member)];
    }
}

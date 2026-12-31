using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.ResultCodeReport;

/// <summary>The lines of the members a refresh rewrote, in the refreshed solution (FDW-6097).</summary>
internal static class RefreshSpans
{
    /// <summary>Finds each rewritten member by its file and the line of its name.</summary>
    /// <param name="solution">The refreshed solution.</param>
    /// <param name="members">Every member the refresh looked at.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The lines of each rewritten member.</returns>
    public static async Task<List<RefreshSpan>> Of(Solution solution, IReadOnlyList<ResultCodeRefreshMember> members, CancellationToken cancellationToken)
    {
        var spans = new List<RefreshSpan>();
        foreach (var member in members.Where(member => member.Outcome == ResultCodeRefreshOutcome.Rewritten))
        {
            foreach (var id in solution.GetDocumentIdsWithFilePath(member.FilePath))
            {
                if (await solution.GetDocument(id)!.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root)
                {
                    continue;
                }

                spans.AddRange(root.DescendantNodes().OfType<MethodDeclarationSyntax>()
                    .Where(method => method.Identifier.GetLocation().GetLineSpan().StartLinePosition.Line + 1 == member.Line)
                    .Select(method => method.GetLocation().GetLineSpan())
                    .Select(span => new RefreshSpan(member.FilePath, span.StartLinePosition.Line + 1, span.EndLinePosition.Line + 1)));
            }
        }

        return spans;
    }
}

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.CodeFixes;

/// <summary>The edit of the refresh (FDW-6097): the argument list of an existing <c>[ReturnsResultCodes]</c> line, and nothing else (a line is never added or removed).</summary>
internal static class ResultCodeRefreshEdits
{
    /// <summary>Gives each line its numbers.</summary>
    /// <param name="solution">The solution.</param>
    /// <param name="rewrites">The lines to rewrite, by document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The solution with the lines rewritten, and the documents that changed.</returns>
    public static async Task<(Solution Solution, List<DocumentId> Changed)> ApplyAsync(
        Solution solution,
        Dictionary<DocumentId, List<RefreshRewrite>> rewrites,
        CancellationToken cancellationToken)
    {
        var edited = solution;
        var changed = new List<DocumentId>();
        foreach (var pair in rewrites)
        {
            if (solution.GetDocument(pair.Key) is not { } document ||
                await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root)
            {
                continue;
            }

            // Why found again by span: the nodes were read from an earlier root of the document, and a node is replaced only in the root it is in.
            var targets = pair.Value.ToDictionary(rewrite => rewrite.Attribute.Span, rewrite => rewrite.Numbers);
            var attributes = root.DescendantNodes().OfType<AttributeSyntax>().Where(attribute => targets.ContainsKey(attribute.Span)).ToList();
            edited = edited.WithDocumentSyntaxRoot(pair.Key, root.ReplaceNodes(attributes, (original, _) => With(original, targets[original.Span])));
            changed.Add(pair.Key);
        }

        return (edited, changed);
    }

    // Why no argument list for no number: the runner writes a list that holds no failure code as the bare form, [ReturnsResultCodes].
    private static AttributeSyntax With(AttributeSyntax attribute, List<int> numbers) =>
        numbers.Count == 0
            ? attribute.WithArgumentList(null)
            : attribute.WithArgumentList(SyntaxFactory.AttributeArgumentList(SyntaxFactory.SeparatedList<AttributeArgumentSyntax>(AttributeEdits.Arguments([], numbers))));
}

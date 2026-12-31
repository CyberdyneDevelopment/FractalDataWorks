using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;

namespace Fdw.CodeFixes;

/// <summary>
/// Code fix for FDW082 (FDW-8772): a <c>Value</c> read on a union <c>Result&lt;T&gt;</c> that a success check guards moves with its check, the
/// check to <c>x.HasSucceeded(out var v)</c> and each read it guards to <c>v</c> (<see cref="ValueReadMove"/>).
/// </summary>
/// <remarks>
/// <para>
/// In a test project a read no check guards becomes <c>ShouldHaveSucceeded()</c> instead (<see cref="TestValueRead"/>), which asserts the success.
/// </para>
/// <para>
/// A read no check guards, a reassigned variable, a <c>Value</c> read off a call with no variable, and a <c>Value</c> on <c>Result</c> or <c>Unsuccessful</c> (which carry no payload) are left
/// as they are, still reported, for a person: what was meant there depends on the code around it.
/// </para>
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(UnionValueReadCodeFixProvider)), Shared]
public class UnionValueReadCodeFixProvider : CodeFixProvider
{
    private const string Title = "Read the value through HasSucceeded";

    /// <inheritdoc/>
    public sealed override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create("FDW082");

    /// <inheritdoc/>
    public sealed override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create((fixAllContext, document, diagnostics) => Rewrite(document, diagnostics, fixAllContext.CancellationToken));

    /// <inheritdoc/>
    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if (await Rewrite(context.Document, ImmutableArray.Create(diagnostic), context.CancellationToken).ConfigureAwait(false) is not { } fixedDocument)
                continue;

            context.RegisterCodeFix(CodeAction.Create(Title, _ => Task.FromResult(fixedDocument), equivalenceKey: Title), diagnostic);
        }
    }

    // Why one fix moves every read of the variable: the check becomes HasSucceeded, and a read it guards left as x.Value would read the case
    // still, so the plan is the whole variable's, whichever read is reported, and Fix All writes it once.
    private static async Task<Document?> Rewrite(Document document, ImmutableArray<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root ||
            await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not { } model)
        {
            return null;
        }

        var moved = new Dictionary<SyntaxNode, Func<SyntaxNode, SyntaxNode>>();
        foreach (var diagnostic in diagnostics)
        {
            var node = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
            if (ValueReadMove.For(node, model, cancellationToken) is { } reads)
            {
                foreach (var (read, rewrite) in reads)
                {
                    moved[read] = rewrite;
                }
            }
            else if (TestValueRead.For(node, model, cancellationToken) is { } asserted)
            {
                moved[asserted.Node] = asserted.Rewrite;
            }
        }

        return moved.Count == 0 ? null : document.WithSyntaxRoot(root.ReplaceNodes(moved.Keys, (original, current) => moved[original](current)));
    }
}

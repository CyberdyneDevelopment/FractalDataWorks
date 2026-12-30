using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Composition;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.CodeFixes;

/// <summary>
/// Code fix for the result-code rules (FDW-5478): on a failure branch that does not deal with the failure (FDW064) it writes the dispatch
/// through ResultTypes, on a return outside the declared list (FDW065) it adds the codes to the method's list, and on a method with no
/// list (FDW066) it writes one.
/// </summary>
/// <remarks>
/// <para>
/// The edit is per method, not per site: many diagnostics of one method write its list once. Fix All is the provider's own,
/// <see cref="ResultCodeFixAllProvider"/>, which does that across a document, a project or a solution.
/// </para>
/// <para>
/// The fix writes what the analyzers state as diagnostic properties and nothing else. A diagnostic without them (the analyzer could not
/// work the codes out, or the failure branch does not end in a return) gets no action, and the code is left for the author.
/// </para>
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ResultCodeFixProvider)), Shared]
public sealed class ResultCodeFixProvider : CodeFixProvider
{
    /// <summary>Gets the diagnostic IDs this provider fixes, for the provider and for its Fix All.</summary>
    internal static ImmutableArray<string> FixableIds { get; } = ["FDW064", "FDW065", "FDW066"];

    /// <summary>
    /// Gets the diagnostic IDs that this provider can fix.
    /// </summary>
    public override ImmutableArray<string> FixableDiagnosticIds => FixableIds;

    /// <summary>
    /// Gets the fix all provider for this code fix provider.
    /// </summary>
    /// <returns>The fix all provider, which edits each method once.</returns>
    public override FixAllProvider GetFixAllProvider() => ResultCodeFixAllProvider.Instance;

    /// <summary>
    /// Registers the action for each diagnostic that carries what the fix needs.
    /// </summary>
    /// <param name="context">The code fix context.</param>
    /// <returns>A completed task.</returns>
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if (!ResultCodeEdits.CanFix(diagnostic) || await IsOverridableMember(context, diagnostic).ConfigureAwait(false))
            {
                continue;
            }

            var title = ResultCodeFixAllProvider.TitleOf(diagnostic.Id);
            context.RegisterCodeFix(
                CodeAction.Create(
                    title,
                    cancellationToken => ResultCodeEdits.ApplyAsync(context.Document, new List<Diagnostic> { diagnostic }, cancellationToken),
                    equivalenceKey: title),
                diagnostic);
        }
    }

    // Why no action for FDW066 on a member that can be overridden: one diagnostic cannot see the overrides, so the list it would write is the
    // body's alone, which is narrower than the contract and recreates FDW065 on every override. The solve (Fix All, the runner) writes it.
    private static async Task<bool> IsOverridableMember(CodeFixContext context, Diagnostic diagnostic)
    {
        if (!string.Equals(diagnostic.Id, "FDW066", System.StringComparison.Ordinal) ||
            await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false) is not { } root ||
            await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false) is not { } model ||
            root.FindNode(diagnostic.Location.SourceSpan).AncestorsAndSelf().OfType<MethodDeclarationSyntax>().FirstOrDefault() is not { } method)
        {
            return false;
        }

        return model.GetDeclaredSymbol(method, context.CancellationToken) is IMethodSymbol symbol && ContractMembers.IsOverridable(symbol);
    }
}

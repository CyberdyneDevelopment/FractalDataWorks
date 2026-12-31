using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;

namespace Fdw.CodeFixes;

/// <summary>
/// Code fix for FDW013: the success check gets an <c>else if (x.IsFailure || x.IsCancelled)</c> that passes the result up
/// (<see cref="ResultPassedUp"/>). It is offered only where the function around the check returns a result.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(UnhandledFailurePathCodeFixProvider)), Shared]
public class UnhandledFailurePathCodeFixProvider : CodeFixProvider
{
    private const string Title = "Pass the failure or the cancel up";

    /// <inheritdoc/>
    public sealed override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create("FDW013");

    /// <inheritdoc/>
    public sealed override FixAllProvider GetFixAllProvider() => WellKnownFixAllProviders.BatchFixer;

    /// <inheritdoc/>
    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        if (await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false) is not { } root ||
            await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false) is not { } model)
        {
            return;
        }

        var diagnostic = context.Diagnostics.First();
        if (Rewrite(root, root.FindNode(diagnostic.Location.SourceSpan), model, context.CancellationToken) is { } rewritten)
        {
            context.RegisterCodeFix(
                CodeAction.Create(Title, cancellationToken => DocumentLineEnds.Format(context.Document, rewritten, cancellationToken), equivalenceKey: Title),
                diagnostic);
        }
    }

    private static SyntaxNode? Rewrite(SyntaxNode root, SyntaxNode node, SemanticModel model, CancellationToken cancellationToken) =>
        node.AncestorsAndSelf().OfType<IfStatementSyntax>().FirstOrDefault() is { } check &&
        Received(check.Condition) is { } received &&
        ResultPassedUp.Statement(
            received.Identifier.ValueText, model.GetTypeInfo(received, cancellationToken).Type, check, model, cancellationToken) is { } passedUp
            ? root.ReplaceNode(
                check,
                check.WithElse(SyntaxFactory.ElseClause(passedUp))
                    .WithTrailingTrivia(check.GetTrailingTrivia())
                    .WithAdditionalAnnotations(Formatter.Annotation))
            : null;

    // The checked result: `x` in x.IsSuccess, !x.IsFailure and x.HasSucceeded(out var v), alone or in a condition joined by &&, the left one first.
    private static IdentifierNameSyntax? Received(ExpressionSyntax condition) => condition switch
    {
        ParenthesizedExpressionSyntax parenthesized => Received(parenthesized.Expression),
        PrefixUnaryExpressionSyntax negated when negated.IsKind(SyntaxKind.LogicalNotExpression) => Received(negated.Operand),
        BinaryExpressionSyntax both when both.IsKind(SyntaxKind.LogicalAndExpression) && Received(both.Left) is { } left => left,
        BinaryExpressionSyntax both when both.IsKind(SyntaxKind.LogicalAndExpression) => Received(both.Right),
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "HasSucceeded" } succeeded } => Received(succeeded),
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: "IsSuccess" or "IsFailure" or "HasSucceeded", Expression: IdentifierNameSyntax received } => received,
        _ => null,
    };
}

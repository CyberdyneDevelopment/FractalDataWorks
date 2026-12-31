using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;

namespace Fdw.CodeFixes;

/// <summary>
/// Code fix for FDW014: the message the catch block logs goes into the result it returns. A block that returns nothing returns
/// <c>Failure.From(&lt;the logging call&gt;)</c>; a <c>Succeeded(value)</c> with no message gets the logged one after its value. It is offered only
/// where the block's last logging call returns a message, and, for a new return, where the function answers a result.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(ExceptionNotPropagatedCodeFixProvider)), Shared]
public class ExceptionNotPropagatedCodeFixProvider : CodeFixProvider
{
    private const string Title = "Put the logged message in the result";

    private const string Message = "exceptionMessage";

    /// <inheritdoc/>
    public sealed override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create("FDW014");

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

    private static SyntaxNode? Rewrite(SyntaxNode root, SyntaxNode node, SemanticModel model, CancellationToken cancellationToken)
    {
        var symbols = ResultCodeSymbols.For(model.Compilation);
        if (node.AncestorsAndSelf().OfType<CatchClauseSyntax>().FirstOrDefault()?.Block is not { } block ||
            block.Statements.OfType<ExpressionStatementSyntax>()
                .LastOrDefault(statement => symbols.IsMessage(model.GetTypeInfo(statement.Expression, cancellationToken).Type)) is not { } logged)
        {
            return null;
        }

        if (!block.DescendantNodes().OfType<ReturnStatementSyntax>().Any())
        {
            return logged == block.Statements.Last() && ResultPassedUp.ReturnedAt(block, model, cancellationToken) is not null
                ? root.ReplaceNode(
                    logged,
                    SyntaxFactory.ParseStatement("return " + ResultPassedUp.Failure(model, logged.SpanStart) + ".From(" + logged.Expression.WithoutTrivia().ToFullString() + ");")
                        .WithTriviaFrom(logged)
                        .WithAdditionalAnnotations(Formatter.Annotation))
                : null;
        }

        return block.Statements.OfType<ReturnStatementSyntax>().FirstOrDefault() is
               { Expression: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Succeeded" } } succeeded } returned &&
               logged.SpanStart < returned.SpanStart &&
               !model.LookupSymbols(logged.SpanStart, name: Message).Any()
            ? root.ReplaceNodes(
                new SyntaxNode[] { logged, succeeded },
                (original, _) => original == logged
                    ? SyntaxFactory.ParseStatement("var " + Message + " = " + logged.Expression.WithoutTrivia().ToFullString() + ";")
                        .WithTriviaFrom(logged)
                        .WithAdditionalAnnotations(Formatter.Annotation)
                    : succeeded.AddArgumentListArguments(SyntaxFactory.Argument(SyntaxFactory.IdentifierName(Message)))
                        .WithAdditionalAnnotations(Formatter.Annotation))
            : null;
    }
}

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
/// Code fix for FDW015: a new failure made from another result's messages, code, details or reason becomes that result passed up
/// (<see cref="ResultPassedUp"/>), so its whole chain goes with it. It is offered only where the failure stands for a result the other one can be
/// passed up as: <c>Failure.From(...)</c> returned, assigned or handed over as a <c>Result</c> or <c>Result&lt;T&gt;</c>, or wrapped in
/// <c>new Result&lt;T&gt;(...)</c>.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(BrokenResultChainCodeFixProvider)), Shared]
public class BrokenResultChainCodeFixProvider : CodeFixProvider
{
    private const string Title = "Pass the result up";

    /// <inheritdoc/>
    public sealed override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create("FDW015");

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
        if (Rewrite(root, root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true), model, context.CancellationToken) is { } rewritten)
        {
            context.RegisterCodeFix(
                CodeAction.Create(Title, _ => Task.FromResult(context.Document.WithSyntaxRoot(rewritten)), equivalenceKey: Title),
                diagnostic);
        }
    }

    private static SyntaxNode? Rewrite(SyntaxNode root, SyntaxNode node, SemanticModel model, CancellationToken cancellationToken) =>
        node.AncestorsAndSelf().OfType<InvocationExpressionSyntax>().FirstOrDefault() is { } failure &&
        failure.ArgumentList.Arguments.Select(argument => Received(argument.Expression)).FirstOrDefault(received => received is not null) is { } received &&
        ResultPassedUp.As(
            received.Identifier.ValueText,
            model.GetTypeInfo(received, cancellationToken).Type,
            model.GetTypeInfo(Standing(failure, model, cancellationToken), cancellationToken).ConvertedType,
            model,
            failure.SpanStart) is { } passedUp
            ? root.ReplaceNode(
                Standing(failure, model, cancellationToken),
                SyntaxFactory.ParseExpression(passedUp).WithTriviaFrom(Standing(failure, model, cancellationToken)))
            : null;

    // What stands for the failure: the failure itself where the union converts it, or the `new Result<T>(...)` written around it where it does not.
    private static ExpressionSyntax Standing(InvocationExpressionSyntax failure, SemanticModel model, CancellationToken cancellationToken) =>
        failure.Parent is ArgumentSyntax { Parent: ArgumentListSyntax { Arguments.Count: 1, Parent: BaseObjectCreationExpressionSyntax created } } &&
        ResultCodeSymbols.For(model.Compilation).IsUnion(model.GetTypeInfo(created, cancellationToken).Type)
            ? created
            : failure;

    // The result an argument is read from: `x` in x.Messages, x.Messages.ToArray(), x.Code, x.Details and x.FailureReason().
    private static IdentifierNameSyntax? Received(ExpressionSyntax argument) => argument switch
    {
        InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax called } => Received(called),
        MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax received } => received,
        MemberAccessExpressionSyntax { Expression: MemberAccessExpressionSyntax inner } => Received(inner),
        _ => null,
    };
}

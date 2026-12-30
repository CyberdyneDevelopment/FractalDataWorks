using System;
using System.Collections.Generic;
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

namespace Fdw.CodeFixes;

/// <summary>
/// Code fix for FDW072 (FDW-7042): rewrites <c>x.IsFailure</c> to <c>!x.IsSuccess</c> where it decides that x is passed up (<c>!x.IsFailure</c>
/// becomes <c>x.IsSuccess</c>), so a cancel is passed up: a cancel is not a failure (FDW-6067), and
/// <c>IsFailure</c> is false for it.
/// </summary>
/// <remarks>
/// <para>
/// A <c>FailureReason()</c> or <c>FailureResultCode()</c> read of x inside the branch the rewrite opens to a cancel is put behind its own
/// <c>if (x.IsFailure)</c>: a cancel has no failure's reason, and FDW070 reports such a read behind <c>!x.IsSuccess</c> (FDW-5420). Only a read
/// that stands in a statement of its own in a block can be put there; a read in the statement that passes x up, in a declaration, in a
/// conditional's arm or in a statement not in a block cannot, and then the guard is left as it is for a person, with FDW072 still reported.
/// </para>
/// <para>
/// Fix All rewrites every guard of a document in one pass. The action is offered only for a diagnostic the fix can write: an action that changes
/// nothing offers nothing, and the code fix test refuses it (strict build r302). A guard it cannot write stays reported for a person.
/// </para>
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(CancelSkipsPassUpCodeFixProvider)), Shared]
public class CancelSkipsPassUpCodeFixProvider : CodeFixProvider
{
    private const string Title = "Check !IsSuccess, which passes a cancel up as well";

    private const string Indent = "    ";

    /// <inheritdoc/>
    public sealed override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create("FDW072");

    /// <inheritdoc/>
    public sealed override FixAllProvider GetFixAllProvider() =>
        FixAllProvider.Create((fixAllContext, document, diagnostics) => Rewrite(document, diagnostics, fixAllContext.CancellationToken));

    /// <inheritdoc/>
    public sealed override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if (await Rewrite(context.Document, ImmutableArray.Create(diagnostic), context.CancellationToken).ConfigureAwait(false) is not { } fixedDocument)
            {
                continue;
            }

            context.RegisterCodeFix(CodeAction.Create(Title, _ => Task.FromResult(fixedDocument), equivalenceKey: Title), diagnostic);
        }
    }

    private static async Task<Document?> Rewrite(Document document, ImmutableArray<Diagnostic> diagnostics, CancellationToken cancellationToken)
    {
        if (await document.GetSyntaxRootAsync(cancellationToken).ConfigureAwait(false) is not { } root ||
            await document.GetSemanticModelAsync(cancellationToken).ConfigureAwait(false) is not { } model)
        {
            return null;
        }

        var symbols = ResultCodeSymbols.For(model.Compilation);
        var guards = new Dictionary<SyntaxNode, MemberAccessExpressionSyntax>();
        var wraps = new Dictionary<SyntaxNode, ExpressionSyntax>();
        foreach (var diagnostic in diagnostics)
        {
            if (root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true)
                    .AncestorsAndSelf()
                    .OfType<MemberAccessExpressionSyntax>()
                    .FirstOrDefault(candidate => FailureGuardPassUp.IsResultIsFailure(candidate, model, symbols, cancellationToken)) is not { } access ||
                FailureGuardPassUp.PassedUpPath(access, model, symbols, cancellationToken) is not { } path ||
                ReadsToGuard(path, ResultGuards.Key(access.Expression), model, symbols, cancellationToken) is not { } reads)
            {
                continue;
            }

            foreach (var read in reads)
            {
                wraps[read] = access.Expression;
            }

            guards[access.Parent is PrefixUnaryExpressionSyntax negated && negated.IsKind(SyntaxKind.LogicalNotExpression) ? negated : access] = access;
        }

        if (guards.Count == 0)
        {
            return null;
        }

        return document.WithSyntaxRoot(root.ReplaceNodes(
            guards.Keys.Concat(wraps.Keys),
            (original, rewritten) =>
            {
                if (wraps.TryGetValue(original, out var receiver))
                {
                    return Guarded((StatementSyntax)rewritten, receiver);
                }

                var access = guards[original];
                var success = access.WithName(SyntaxFactory.IdentifierName("IsSuccess").WithTriviaFrom(access.Name));
                return original is PrefixUnaryExpressionSyntax
                    ? success.WithTriviaFrom(original)
                    : SyntaxFactory.PrefixUnaryExpression(SyntaxKind.LogicalNotExpression, success.WithoutTrivia()).WithTriviaFrom(original);
            }));
    }

    /// <summary>
    /// The statements of <paramref name="path"/> that read the failure of the result <paramref name="key"/> and must be put behind their own
    /// <c>IsFailure</c>; <see langword="null"/> when a read stands where it cannot be (see the remarks of the type).
    /// </summary>
    private static List<StatementSyntax>? ReadsToGuard(SyntaxNode path, string key, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        var statements = new List<StatementSyntax>();
        foreach (var read in ResultDealing.Walk(path).OfType<InvocationExpressionSyntax>().Where(invocation => IsFailureRead(invocation, key, model, cancellationToken)))
        {
            if (path is not StatementSyntax ||
                read.FirstAncestorOrSelf<StatementSyntax>() is not ExpressionStatementSyntax { Parent: BlockSyntax } statement ||
                ResultDealing.Deals(statement, key, model, symbols, cancellationToken) ||
                !statement.GetTrailingTrivia().Any(trivia => trivia.IsKind(SyntaxKind.EndOfLineTrivia)))
            {
                return null;
            }

            if (!IsBehindFailureCheck(statement, path, key) && !statements.Contains(statement))
            {
                statements.Add(statement);
            }
        }

        return statements;
    }

    // Why the check of the receiver's text: FailureReason() and FailureResultCode() are extensions of Fdw.Results, called as r.FailureReason()
    // or FailureMessageExtensions.FailureReason(r); the result is matched by its text, as the guards match it.
    private static bool IsFailureRead(InvocationExpressionSyntax invocation, string key, SemanticModel model, CancellationToken cancellationToken)
    {
        if (invocation.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "FailureReason" or "FailureResultCode" } member)
        {
            return false;
        }

        var receiver = invocation.ArgumentList.Arguments.Count switch
        {
            0 => member.Expression,
            1 => invocation.ArgumentList.Arguments[0].Expression,
            _ => null,
        };

        return receiver is not null &&
               string.Equals(ResultGuards.Key(receiver), key, StringComparison.Ordinal) &&
               model.GetSymbolInfo(invocation, cancellationToken).Symbol is IMethodSymbol method &&
               string.Equals(method.ContainingType?.ContainingNamespace?.ToDisplayString(), "Fdw.Results", StringComparison.Ordinal);
    }

    // Why the walk stops at the path: a check outside it is the guard being rewritten, which a cancel passes once it is rewritten.
    private static bool IsBehindFailureCheck(StatementSyntax statement, SyntaxNode path, string key)
    {
        for (SyntaxNode current = statement;!ReferenceEquals(current, path) && current.Parent is { } parent; current = parent)
        {
            if (parent is IfStatementSyntax check && ReferenceEquals(check.Statement, current) &&
                (ResultStateGuards.When(check.Condition, key, true) & (ResultStateGuards.Cancelled | ResultStateGuards.Success)) == 0)
            {
                return true;
            }
        }

        return false;
    }

    // Why the text is built and parsed: the statement keeps its own text, its continuation lines move one indent in, and the new lines take the
    // document's line end and the statement's indentation, so nothing depends on a formatter.
    private static StatementSyntax Guarded(StatementSyntax statement, ExpressionSyntax receiver)
    {
        var lineEnd = statement.GetTrailingTrivia().First(trivia => trivia.IsKind(SyntaxKind.EndOfLineTrivia)).ToFullString();
        var indent = string.Concat(statement.GetLeadingTrivia().Reverse().TakeWhile(trivia => trivia.IsKind(SyntaxKind.WhitespaceTrivia)).Select(trivia => trivia.ToFullString()));
        var body = statement.WithoutTrivia().ToFullString().Replace(lineEnd, lineEnd + Indent);
        var text = "if (" + receiver.WithoutTrivia().ToFullString() + ".IsFailure)" + lineEnd +
                   indent + "{" + lineEnd +
                   indent + Indent + body + lineEnd +
                   indent + "}";

        return SyntaxFactory.ParseStatement(text)
            .WithLeadingTrivia(statement.GetLeadingTrivia())
            .WithTrailingTrivia(statement.GetTrailingTrivia());
    }
}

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
/// Code fix for FDW074 (FDW-7824): puts the cancel pass-up guard first, <c>if (x.IsCancelled) return x;</c> (or
/// <c>return x.PassUp&lt;T&gt;();</c> or <c>return x.WithoutValue();</c> where the result types differ), so a cancel of <c>x</c> goes up whole and never reaches the new failure.
/// A real failure takes the same branch as before, with the same code. It also fixes FDW075 (FDW-7885), FDW074's mirror, the same way: the guard
/// goes first, so a cancel never reaches the success it was answered with, nor the success path after an exit it skipped.
/// </summary>
/// <remarks>
/// <para>
/// The guard goes just before the outermost statement of the method that checks <c>x</c> on the way from the failure up, inside the same block, so
/// it runs after <c>x</c> is set and before anything reads it. It is offered only where the member, lambda or local function the failure is in returns a
/// result (or a task of one): elsewhere the place answers something other than a result, and FDW-6067's stage 4 decides what a cancel becomes there.
/// </para>
/// <para>
/// Fix All writes one guard per checked result and statement, however many failures it covers.
/// </para>
/// </remarks>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(CancelRebuiltAsFailureCodeFixProvider)), Shared]
public class CancelRebuiltAsFailureCodeFixProvider : CodeFixProvider
{
    private const string Title = "Pass the cancel up first";

    /// <inheritdoc/>
    public sealed override ImmutableArray<string> FixableDiagnosticIds => ImmutableArray.Create("FDW074", "FDW075");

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
        var guards = new Dictionary<StatementSyntax, List<string>>();
        foreach (var diagnostic in diagnostics)
        {
            if (Reported(root, diagnostic, model, symbols, cancellationToken) is not (var failure, var received) ||
                Guard(failure, received, model, cancellationToken) is not { } guard ||
                InsertionPoint(failure, ResultGuards.Key(received)) is not { } before)
            {
                continue;
            }

            if (!guards.TryGetValue(before, out var texts))
            {
                texts = [];
                guards[before] = texts;
            }

            if (!texts.Contains(guard, StringComparer.Ordinal))
            {
                texts.Add(guard);
            }
        }

        if (guards.Count == 0)
        {
            return null;
        }

        return document.WithSyntaxRoot(root.ReplaceNodes(
            guards.Keys.Select(statement => (BlockSyntax)statement.Parent!).Distinct(),
            (original, rewritten) => WithGuards(original, rewritten, guards)));
    }

    // The node a diagnostic is about and the result whose cancel reaches it: FDW074's new failure, or FDW075's success, the arm a cancel takes, or the
    // condition of the exit a cancel skips. Null when the diagnostic no longer holds.
    private static (SyntaxNode Node, ExpressionSyntax Received)? Reported(
        SyntaxNode root, Diagnostic diagnostic, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        var found = root.FindNode(diagnostic.Location.SourceSpan, getInnermostNodeForTie: true);
        if (!string.Equals(diagnostic.Id, "FDW075", StringComparison.Ordinal))
        {
            foreach (var candidate in found.AncestorsAndSelf().OfType<InvocationExpressionSyntax>())
            {
                if (CancelRebuild.FailureACancelReaches(candidate, model, symbols, cancellationToken) is { } received)
                {
                    return (candidate, received);
                }
            }

            return null;
        }

        if (found.AncestorsAndSelf()
                .OfType<InvocationExpressionSyntax>()
                .FirstOrDefault(candidate => CancelRebuild.IsNewSuccess(candidate, model, symbols, cancellationToken)) is { } success &&
            CancelRebuild.CancelReaching(success, model, symbols, cancellationToken) is { } reached)
        {
            return (success, reached);
        }

        // A helper in the same file that answers a handed cancel with a success (FDW-7870).
        foreach (var call in found.AncestorsAndSelf().OfType<InvocationExpressionSyntax>())
        {
            if (HandedCancel.Rebuilt(call, model, symbols, cancellationToken) is (var handed, HandedCancelAnswer.RebuildsAsSuccess))
            {
                return (call, handed);
            }
        }

        foreach (var conditional in found.AncestorsAndSelf().OfType<ConditionalExpressionSyntax>())
        {
            if (CancelRebuild.ArmACancelTakes(conditional, model, symbols, cancellationToken) is (var arm, var taken) && arm.Span.Contains(diagnostic.Location.SourceSpan))
            {
                return (arm, taken);
            }
        }

        if (found.AncestorsAndSelf().OfType<IfStatementSyntax>().FirstOrDefault() is not { } exit)
        {
            return null;
        }

        // The exit a cancel skips, or the failure-only act it skips (FDW-7870): both are fixed by the cancel pass-up guard before the if.
        if (CancelRebuild.ExitACancelSkips(exit, model, symbols, cancellationToken) is { } skipped)
        {
            return (exit.Condition, skipped);
        }

        return CancelRebuild.ActACancelSkips(exit, model, symbols, cancellationToken) is { } acted ? (exit.Condition, acted) : null;
    }

    // The guard's text, or null when the function the failure is in does not return a result.
    private static string? Guard(SyntaxNode failure, ExpressionSyntax received, SemanticModel model, CancellationToken cancellationToken)
    {
        var name = received.WithoutTrivia().ToString();
        return ResultPassedUp.As(
            name,
            model.GetTypeInfo(received, cancellationToken).Type,
            ResultPassedUp.ReturnedAt(failure, model, cancellationToken),
            model,
            failure.SpanStart) is { } passedUp
            ? "if (" + name + ".IsCancelled) return " + passedUp + ";"
            : null;
    }

    // The outermost statement, on the way from the failure up to its function, that checks the result and sits in a block: an enclosing statement
    // or an earlier one of the same block. Null when there is none, or when it has no line end to copy (the guard takes the document's).
    private static StatementSyntax? InsertionPoint(SyntaxNode failure, string key)
    {
        StatementSyntax? found = null;
        for (var node = failure; node is not null; node = node.Parent)
        {
            if (node is AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or MemberDeclarationSyntax)
            {
                break;
            }

            if (node is not StatementSyntax statement || statement.Parent is not BlockSyntax block)
            {
                continue;
            }

            foreach (var sibling in block.Statements)
            {
                if (sibling.SpanStart > statement.SpanStart)
                {
                    break;
                }

                if (CancelRebuild.Checks(sibling, key))
                {
                    found = sibling;
                    break;
                }
            }
        }

        return found is not null && LineEnd(found) is not null ? found : null;
    }

    // The block with each guard put in as a statement of its own just before the statement it guards: the guard takes that statement's leading
    // trivia (its blank lines and comments), is followed by a blank line, and the statement keeps its indentation.
    private static BlockSyntax WithGuards(BlockSyntax original, BlockSyntax rewritten, Dictionary<StatementSyntax, List<string>> guards)
    {
        var statements = rewritten.Statements;
        for (var index = original.Statements.Count - 1; index >= 0; index--)
        {
            if (!guards.TryGetValue(original.Statements[index], out var texts))
            {
                continue;
            }

            var current = statements[index];
            var lineEnd = SyntaxFactory.EndOfLine(LineEnd(original.Statements[index])!);
            var indent = SyntaxFactory.TriviaList(current.GetLeadingTrivia().Reverse().TakeWhile(trivia => trivia.IsKind(SyntaxKind.WhitespaceTrivia)).Reverse());
            var inserted = new List<StatementSyntax>();
            for (var position = 0; position < texts.Count; position++)
            {
                inserted.Add(SyntaxFactory.ParseStatement(texts[position])
                    .WithLeadingTrivia(position == 0 ? current.GetLeadingTrivia() : indent)
                    .WithTrailingTrivia(lineEnd, lineEnd));
            }

            inserted.Add(current.WithLeadingTrivia(indent));
            statements = statements.RemoveAt(index).InsertRange(index, inserted);
        }

        return rewritten.WithStatements(statements);
    }

    private static string? LineEnd(StatementSyntax statement) =>
        statement.GetTrailingTrivia().Where(trivia => trivia.IsKind(SyntaxKind.EndOfLineTrivia)).Select(trivia => trivia.ToFullString()).FirstOrDefault();
}

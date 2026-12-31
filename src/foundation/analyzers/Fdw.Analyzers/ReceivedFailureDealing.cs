using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace Fdw.Analyzers;

/// <summary>
/// What FDW064 takes as dealing with a received failure (FDW-10707): what <see cref="ResultDealing"/> reads, the result handed whole to
/// something that takes a result, its end stated with <c>LogAndEnd</c>, and a branch that falls on to code that always deals with it.
/// </summary>
/// <remarks>
/// Why apart from <see cref="ResultDealing"/>: the cancel rules (FDW070, FDW072, FDW074, FDW075) and FDW013 read that class to find a
/// result passed up to the caller, which none of these is.
/// </remarks>
internal static class ReceivedFailureDealing
{
    /// <summary>Whether <paramref name="region"/>, a branch the failure of <paramref name="key"/> takes, deals with it or falls on to code that does.</summary>
    /// <param name="region">The branch: a statement, or the arm of a conditional expression.</param>
    /// <param name="key">The received result.</param>
    /// <param name="scope">The block that declares the received result.</param>
    /// <param name="model">The semantic model.</param>
    /// <param name="symbols">The result symbols.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns><see langword="true"/> when the failure is dealt with.</returns>
    public static bool Deals(
        SyntaxNode region, string key, BlockSyntax scope, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken) =>
        DealsWithin(region, key, model, symbols, cancellationToken) ||
        (region is ExpressionSyntax arm
            ? ArmFallsOnToDeal(arm, key, scope, model, symbols, cancellationToken)
            : FallsOnToDeal((StatementSyntax)region, key, scope, model, symbols, cancellationToken));

    /// <summary>Whether <paramref name="scope"/> holds a deal with <paramref name="key"/> that is not known to run on a success only.</summary>
    /// <param name="scope">The nodes looked in.</param>
    /// <param name="key">The received result.</param>
    /// <param name="model">The semantic model.</param>
    /// <param name="symbols">The result symbols.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns><see langword="true"/> when a deal is held.</returns>
    public static bool HoldsDeal(
        IEnumerable<SyntaxNode> scope, string key, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken) =>
        scope.SelectMany(ResultDealing.Walk).Any(node =>
            IsDeal(node, key, model, symbols, cancellationToken) && !ResultGuards.IsGuarded(node, key, success: true));

    private static bool DealsWithin(SyntaxNode region, string key, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken) =>
        ResultDealing.Deals(region, key, model, symbols, cancellationToken) ||
        ResultDealing.Walk(region).Any(node => IsHandedWhole(node, key, model, symbols, cancellationToken) || IsEnded(node, key, model, symbols, cancellationToken));

    private static bool IsDeal(SyntaxNode node, string key, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken) =>
        node switch
        {
            ReturnStatementSyntax { Expression: { } returned } => ResultDealing.Returns(returned, key),
            InvocationExpressionSyntax invocation =>
                ResultDealing.IsDeal(invocation, key, model, symbols, cancellationToken) || IsEnded(invocation, key, model, symbols, cancellationToken),
            _ => IsHandedWhole(node, key, model, symbols, cancellationToken),
        };

    // The whole result, given to a parameter that is a result: the receiver has the failure with its codes, messages and cause. A log method, and one
    // that answers a bool or a text, keep none of it, and neither does a caller that throws the receiver's answer away.
    private static bool IsHandedWhole(SyntaxNode node, string key, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken) =>
        HandedIn(node, key) is { Parent.Parent: ExpressionSyntax taker } argument &&
        model.GetOperation(argument, cancellationToken) is IArgumentOperation { Parameter: { } parameter } &&
        (node is ArgumentSyntax ? symbols.IsUnion(parameter.Type) : IsCollectionOfUnions(parameter.Type, symbols)) &&
        parameter.ContainingSymbol is IMethodSymbol receiver &&
        !symbols.IsLoggedMessage(receiver) &&
        (receiver.ReturnsVoid || receiver.MethodKind == MethodKind.Constructor || UsesAnswer(receiver, taker, symbols));

    // The argument that holds the result: the result itself, or a collection expression with the result as an element (Failure.Combine([first, second])).
    private static ArgumentSyntax? HandedIn(SyntaxNode node, string key) => node switch
    {
        ArgumentSyntax argument when string.Equals(ResultGuards.Key(argument.Expression), key, StringComparison.Ordinal) => argument,
        ExpressionElementSyntax { Parent: CollectionExpressionSyntax { Parent: ArgumentSyntax holder } } element
            when string.Equals(ResultGuards.Key(element.Expression), key, StringComparison.Ordinal) => holder,
        _ => null,
    };

    private static bool IsCollectionOfUnions(ITypeSymbol type, ResultCodeSymbols symbols) => type switch
    {
        IArrayTypeSymbol array => symbols.IsUnion(array.ElementType),
        INamedTypeSymbol { Arity: 1 } collection => symbols.IsUnion(collection.TypeArguments[0]),
        _ => false,
    };

    // FastEndpoints.Void is empty, so a call that answers it throws nothing away.
    private static bool UsesAnswer(IMethodSymbol receiver, ExpressionSyntax taker, ResultCodeSymbols symbols) =>
        symbols.Unwrap(receiver.ReturnType) is not { SpecialType: SpecialType.System_Boolean or SpecialType.System_String } &&
        (Awaited(taker).Parent is not ExpressionStatementSyntax ||
         symbols.Unwrap(receiver.ReturnType)?.ToDisplayString() is "System.Threading.Tasks.Task" or "System.Threading.Tasks.ValueTask" or "FastEndpoints.Void");

    // The call with the await, the ConfigureAwait and the parentheses around it.
    private static ExpressionSyntax Awaited(ExpressionSyntax call) => call.Parent switch
    {
        AwaitExpressionSyntax awaited => Awaited(awaited),
        ParenthesizedExpressionSyntax parenthesized => Awaited(parenthesized),
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ConfigureAwait", Parent: InvocationExpressionSyntax configured } => Awaited(configured),
        _ => call,
    };

    private static bool IsEnded(SyntaxNode node, string key, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken) =>
        node is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "LogAndEnd" } ended } &&
        string.Equals(ResultGuards.Key(ended.Expression), key, StringComparison.Ordinal) &&
        model.GetSymbolInfo(node, cancellationToken).Symbol is IMethodSymbol method &&
        symbols.IsUnion(method.ContainingType);

    // A conditional that picks something other than a result (the text of a log line) is not the failure's answer: the statement it sits in is, or
    // the code after it. One that picks a result is the answer, and is judged by its arm alone.
    private static bool ArmFallsOnToDeal(
        ExpressionSyntax arm, string key, BlockSyntax scope, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        if (arm.Parent is not ConditionalExpressionSyntax choice ||
            symbols.IsUnion(model.GetTypeInfo(choice, cancellationToken).Type) ||
            symbols.IsUnion(model.GetTypeInfo(choice, cancellationToken).ConvertedType) ||
            choice.FirstAncestorOrSelf<StatementSyntax>() is not { } holder)
        {
            return false;
        }

        return IsSimple(holder) &&
               ResultDealing.Walk(holder).Any(node =>
                   !choice.Span.Contains(node.Span) &&
                   IsDeal(node, key, model, symbols, cancellationToken) &&
                   !ResultGuards.IsGuarded(node, key, success: true)) ||
               (!ResultGuards.EndsInExit(holder) && IsDealtWithAfter(holder, key, scope, model, symbols, cancellationToken));
    }

    private static bool FallsOnToDeal(
        StatementSyntax branch, string key, BlockSyntax scope, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken) =>
        model.AnalyzeControlFlow(branch) is { Succeeded: true, EndPointIsReachable: true, ExitPoints.IsEmpty: true, ReturnStatements.IsEmpty: true } &&
        branch.Ancestors().OfType<IfStatementSyntax>().FirstOrDefault() is { } check &&
        IsDealtWithAfter(check, key, scope, model, symbols, cancellationToken);

    // The statements the failure runs next, outwards to the block that declares the result: the first that always deals with it decides, or the first
    // that leaves without dealing.
    private static bool IsDealtWithAfter(
        StatementSyntax statement, string key, BlockSyntax scope, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        for (var current = statement; current is not null; current = current.Parent?.FirstAncestorOrSelf<StatementSyntax>())
        {
            if (ReferenceEquals(current, scope) || current.Parent is SwitchSectionSyntax)
            {
                return false;
            }

            if (current.Parent is not BlockSyntax block)
            {
                continue;
            }

            foreach (var next in block.Statements.Where(next => next.SpanStart > current.SpanStart))
            {
                if (AlwaysDeals(next, key, model, symbols, cancellationToken))
                {
                    return true;
                }

                if (ResultGuards.EndsInExit(next))
                {
                    return false;
                }
            }
        }

        return false;
    }

    // Whether a failure that reaches the statement is dealt with in it on every path: a statement with no branches of its own, or a check a failure
    // always takes.
    private static bool AlwaysDeals(StatementSyntax statement, string key, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken) =>
        statement switch
        {
            IfStatementSyntax check when ResultGuards.ProvesWhenFalse(check.Condition, key, success: true) =>
                DealsWithin(check.Statement, key, model, symbols, cancellationToken),
            IfStatementSyntax { Else: { } otherwise } check when ResultGuards.ProvesWhenTrue(check.Condition, key, success: true) =>
                DealsWithin(otherwise.Statement, key, model, symbols, cancellationToken),
            _ => IsSimple(statement) && HoldsDeal([statement], key, model, symbols, cancellationToken),
        };

    private static bool IsSimple(StatementSyntax statement) =>
        statement is ReturnStatementSyntax or ExpressionStatementSyntax or LocalDeclarationStatementSyntax or ThrowStatementSyntax ||
        statement.IsKind(SyntaxKind.YieldReturnStatement);
}

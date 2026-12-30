using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.Analyzers;

/// <summary>
/// Whether a piece of code deals with a failure it received: returns it, passes it up, or hands it to ResultTypes (FDW-5476).
/// </summary>
/// <remarks>
/// <para>
/// Dealt with is exactly: the result is returned whole; it is the cause of <c>PassUp</c>, <c>WithoutValue</c>, <c>Caused</c>, <c>Chain</c> or
/// <c>WithDetails</c>; or it is handed to <c>IResultType.Process</c>. A bare check of <c>IsSuccess</c> is not, and a new failure that
/// is made from a message and drops the cause is not (that is the shape FDW015 reports for a copy of its properties).
/// </para>
/// <para>
/// The member is resolved by its real symbol, so a method of the same name on another type does not count. The match of the
/// received result is by the text of its expression, as FDW057 matches it. A deal that sits in a nested lambda or local
/// function is not looked at: it runs later, if at all, and is not this method's answer to the failure.
/// </para>
/// </remarks>
internal static class ResultDealing
{
    /// <summary>
    /// Whether <paramref name="region"/> holds a deal with the result named <paramref name="key"/> (see <see cref="ResultGuards.Key"/>).
    /// </summary>
    public static bool Deals(SyntaxNode region, string key, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        // Why the region itself: the arm of a conditional expression is an expression, not a statement that returns.
        if (region is ExpressionSyntax arm && Returns(arm, key))
        {
            return true;
        }

        foreach (var node in Walk(region))
        {
            if (node is ReturnStatementSyntax { Expression: { } returned } && Returns(returned, key))
            {
                return true;
            }

            if (node is InvocationExpressionSyntax invocation && IsDeal(invocation, key, model, symbols, cancellationToken))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether <paramref name="expression"/> is the result <paramref name="key"/> itself, or a choice between results one of which is.
    /// </summary>
    public static bool Returns(ExpressionSyntax expression, string key) => expression switch
    {
        ParenthesizedExpressionSyntax parenthesized => Returns(parenthesized.Expression, key),
        AwaitExpressionSyntax awaited => Returns(awaited.Expression, key),
        ConditionalExpressionSyntax conditional => Returns(conditional.WhenTrue, key) || Returns(conditional.WhenFalse, key),
        _ => string.Equals(ResultGuards.Key(expression), key, StringComparison.Ordinal),
    };

    /// <summary>
    /// Whether <paramref name="invocation"/> passes the result <paramref name="key"/> up, or hands it to ResultTypes, and its
    /// outcome is used (a call made as a statement throws its outcome away).
    /// </summary>
    public static bool IsDeal(InvocationExpressionSyntax invocation, string key, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        if (invocation.Parent is ExpressionStatementSyntax ||
            model.GetSymbolInfo(invocation, cancellationToken).Symbol is not IMethodSymbol method)
        {
            return false;
        }

        // A union passes the received result on through its own members (FDW-8212): PassUp, WithoutValue, Caused, Chain, WithDetails and an
        // Unsuccessful's ToResult, each called on the received result.
        if (symbols.IsUnion(method.ContainingType) &&
            method.Name is "PassUp" or "WithoutValue" or "Caused" or "Chain" or "WithDetails" or "ToResult")
        {
            return invocation.Expression is MemberAccessExpressionSyntax handed &&
                   string.Equals(ResultGuards.Key(handed.Expression), key, StringComparison.Ordinal);
        }

        // As (ResultConversions) re-types a union whole, a None staying a None, so it hands on the result it is called on (FDW-8863).
        if (ResultCodeSymbols.IsUnionAs(method, symbols))
        {
            return invocation.Expression is MemberAccessExpressionSyntax retyped &&
                   string.Equals(ResultGuards.Key(retyped.Expression), key, StringComparison.Ordinal);
        }

        return symbols.IsProcess(method) && TakesAsArgument(invocation, key);
    }

    /// <summary>
    /// The expressions <paramref name="declaration"/> returns: its expression body, or the operand of each <c>return</c> of its body
    /// that is not inside a lambda or local function. Nothing for a member with no body.
    /// </summary>
    public static IEnumerable<ExpressionSyntax> ReturnedExpressions(MethodDeclarationSyntax declaration)
    {
        if (declaration.ExpressionBody is { } arrow)
        {
            yield return arrow.Expression;
            yield break;
        }

        if (declaration.Body is null)
        {
            yield break;
        }

        foreach (var node in Walk(declaration.Body))
        {
            if (node is ReturnStatementSyntax { Expression: { } returned })
            {
                yield return returned;
            }
        }
    }

    /// <summary>
    /// The expressions <paramref name="lambda"/> returns: its expression body, or the operand of each <c>return</c> of its block body that is not
    /// inside a lambda or local function nested in it (FDW-5881).
    /// </summary>
    public static IEnumerable<ExpressionSyntax> ReturnedExpressions(AnonymousFunctionExpressionSyntax lambda)
    {
        if (lambda.ExpressionBody is { } expression)
        {
            yield return expression;
            yield break;
        }

        if (lambda.Block is null)
        {
            yield break;
        }

        foreach (var node in Walk(lambda.Block))
        {
            if (node is ReturnStatementSyntax { Expression: { } returned })
            {
                yield return returned;
            }
        }
    }

    /// <summary>The nodes under <paramref name="region"/>, leaving out the bodies of lambdas and local functions.</summary>
    public static IEnumerable<SyntaxNode> Walk(SyntaxNode region)
    {
        var pending = new Stack<SyntaxNode>();
        pending.Push(region);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            yield return node;

            foreach (var child in node.ChildNodes())
            {
                if (child is not (LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax))
                {
                    pending.Push(child);
                }
            }
        }
    }

    /// <summary>
    /// The method declaration that <paramref name="node"/> is in, or <see langword="null"/> when a lambda or local function is nearer:
    /// what such a function returns is its own, not the method's.
    /// </summary>
    public static MethodDeclarationSyntax? EnclosingMethod(SyntaxNode node)
    {
        foreach (var ancestor in node.Ancestors())
        {
            if (ancestor is LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax)
            {
                return null;
            }

            if (ancestor is MethodDeclarationSyntax method)
            {
                return method;
            }
        }

        return null;
    }

    private static bool TakesAsArgument(InvocationExpressionSyntax invocation, string key)
    {
        foreach (var argument in invocation.ArgumentList.Arguments)
        {
            // A Result<T> is handed to Process as WithoutValue(), which keeps its failure or cancel (FDW-8863).
            var handed = argument.Expression is InvocationExpressionSyntax
            {
                ArgumentList.Arguments.Count: 0,
                Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "WithoutValue", Expression: { } valued },
            }
                ? valued
                : argument.Expression;
            if (string.Equals(ResultGuards.Key(handed), key, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}

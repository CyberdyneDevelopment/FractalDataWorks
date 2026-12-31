using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.Analyzers;

/// <summary>
/// Where a read of <c>x.IsFailure</c> decides that <c>x</c> is passed up while the other path goes on without it (FDW-7042, FDW072). A cancel
/// is not a failure (FDW-6067), so <c>IsFailure</c> is false for it: it takes the other path and is lost there, most often as a success.
/// </summary>
/// <remarks>
/// <para>Three shapes are read, each judged as <see cref="ResultStateGuards"/> answers, a cancel being neither a success nor a failure:</para>
/// <list type="bullet">
/// <item><description>An <c>if</c> whose condition reads <c>x.IsFailure</c>, where the branch a cancel no longer reaches passes x up and the other
/// path (the other branch, or the code after an <c>if</c> that ends in an exit) does not.</description></item>
/// <item><description>A conditional expression of the same kind: <c>x.IsFailure ? x.PassUp&lt;T&gt;() : Succeeded(...)</c>.</description></item>
/// <item><description>A selector <c>r =&gt; r.IsFailure</c> handed to <c>First</c>, <c>FirstOrDefault</c>, <c>Single</c>, <c>SingleOrDefault</c>,
/// <c>Last</c> or <c>LastOrDefault</c> (directly or through <c>Where</c>), whose pick is passed up: a cancel the guard before it let in is not
/// found, so <c>First</c> throws and <c>FirstOrDefault</c> gives null.</description></item>
/// </list>
/// <para>
/// Passing up is what <see cref="ResultDealing"/> counts as dealing with a result: returning it, making it the cause of <c>PassUp</c>, <c>WithoutValue</c>,
/// <c>Caused</c>, <c>Chain</c> or <c>WithDetails</c>, or handing it to <c>Process</c>; and, for a branch, sending it as an endpoint answers and then
/// returning (<c>await Send.ResultAsync(...x...); return;</c>, FDW-7879). A branch that only logs, counts or reads
/// <c>FailureReason()</c> passes nothing up, so its <c>IsFailure</c> is left alone: a cancel should not be logged as a failure, and FDW057
/// wants <c>IsFailure</c> ahead of <c>FailureReason()</c>. A check of <c>Status.IsFailure</c> is not read at all: it was false for a cancel
/// before FDW-6067 too, and <c>IsFailure</c> now answers it. The code fix (Fdw.CodeFixes) asks the same question, from the same source.
/// </para>
/// </remarks>
internal static class FailureGuardPassUp
{
    private static readonly HashSet<string> Picks = new(StringComparer.Ordinal)
    {
        "First", "FirstOrDefault", "Single", "SingleOrDefault", "Last", "LastOrDefault",
    };

    /// <summary>
    /// The path that passes the result up behind <paramref name="access"/>, a read of <c>IsFailure</c> on a result: the branch of an <c>if</c>
    /// (a statement), the arm of a conditional expression, or the pick of a selector (expressions). <see langword="null"/> when the read is
    /// none of the three shapes.
    /// </summary>
    public static SyntaxNode? PassedUpPath(MemberAccessExpressionSyntax access, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        var key = ResultGuards.Key(access.Expression);
        if (SelectorPick(access, key, model, cancellationToken) is { } pick)
        {
            return PickIsPassedUp(pick, model, symbols, cancellationToken) ? pick : null;
        }

        var condition = ConditionOf(access);
        return condition.Parent switch
        {
            IfStatementSyntax ifStatement when ReferenceEquals(ifStatement.Condition, condition) =>
                BranchPath(ifStatement, key, model, symbols, cancellationToken),
            ConditionalExpressionSyntax conditional when ReferenceEquals(conditional.Condition, condition) =>
                ArmPath(conditional, key, model, symbols, cancellationToken),
            _ => null,
        };
    }

    /// <summary>Whether <paramref name="access"/> is a read of <c>IsFailure</c> on a result.</summary>
    public static bool IsResultIsFailure(MemberAccessExpressionSyntax access, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken) =>
        string.Equals(access.Name.Identifier.ValueText, "IsFailure", StringComparison.Ordinal) &&
        symbols.IsUnion(model.GetTypeInfo(access.Expression, cancellationToken).Type);

    /// <summary>Whether <paramref name="access"/> is the whole body of a lambda, as a selector's read is.</summary>
    public static bool IsSelector(ExpressionSyntax access)
    {
        var body = access;
        while (body.Parent is ParenthesizedExpressionSyntax parenthesized)
        {
            body = parenthesized;
        }

        return body.Parent is LambdaExpressionSyntax lambda && ReferenceEquals(lambda.ExpressionBody, body);
    }

    // Why only through parentheses, !, && and ||: those are the operators ResultStateGuards reads; anything else is not a guard it can judge.
    private static ExpressionSyntax ConditionOf(ExpressionSyntax access)
    {
        var current = access;
        while (current.Parent is ExpressionSyntax parent &&
               (parent is ParenthesizedExpressionSyntax ||
                parent.IsKind(SyntaxKind.LogicalNotExpression) ||
                parent.IsKind(SyntaxKind.LogicalAndExpression) ||
                parent.IsKind(SyntaxKind.LogicalOrExpression)))
        {
            current = parent;
        }

        return current;
    }

    private static StatementSyntax? BranchPath(IfStatementSyntax ifStatement, string key, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        if (!ResultStateGuards.AdmitsCancel(ResultStateGuards.At(ifStatement, key, cancellationToken: cancellationToken)))
        {
            return null;
        }

        var thenDeals = PassesUp(ifStatement.Statement, key, model, symbols, cancellationToken);
        if (thenDeals && !ResultStateGuards.AdmitsCancel(ResultStateGuards.When(ifStatement.Condition, key, true, cancellationToken: cancellationToken)))
        {
            if (ifStatement.Else is { } otherBranch)
            {
                return PassesUp(otherBranch.Statement, key, model, symbols, cancellationToken) ? null : ifStatement.Statement;
            }

            // Why only an exit: a branch that falls through runs the code after it as well, so that code is not the other path.
            return ResultGuards.EndsInExit(ifStatement.Statement) && !LaterCodeDeals(ifStatement, key, model, symbols, cancellationToken)
                ? ifStatement.Statement
                : null;
        }

        return ifStatement.Else is { } elseClause &&
               !thenDeals &&
               PassesUp(elseClause.Statement, key, model, symbols, cancellationToken) &&
               !ResultStateGuards.AdmitsCancel(ResultStateGuards.When(ifStatement.Condition, key, false, cancellationToken: cancellationToken))
            ? elseClause.Statement
            : null;
    }

    private static ExpressionSyntax? ArmPath(ConditionalExpressionSyntax conditional, string key, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        if (!ResultStateGuards.AdmitsCancel(ResultStateGuards.At(conditional, key, cancellationToken: cancellationToken)))
        {
            return null;
        }

        var trueDeals = ResultDealing.Deals(conditional.WhenTrue, key, model, symbols, cancellationToken);
        var falseDeals = ResultDealing.Deals(conditional.WhenFalse, key, model, symbols, cancellationToken);
        if (trueDeals && !falseDeals && !ResultStateGuards.AdmitsCancel(ResultStateGuards.When(conditional.Condition, key, true, cancellationToken: cancellationToken)))
        {
            return conditional.WhenTrue;
        }

        return falseDeals && !trueDeals && !ResultStateGuards.AdmitsCancel(ResultStateGuards.When(conditional.Condition, key, false, cancellationToken: cancellationToken))
            ? conditional.WhenFalse
            : null;
    }

    // A branch passes x up when it deals with x (ResultDealing) or, as an endpoint answers, sends x and returns (FDW-7879).
    internal static bool PassesUp(StatementSyntax branch, string key, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken) =>
        ResultDealing.Deals(branch, key, model, symbols, cancellationToken) || SendsThenReturns(branch, key, model, cancellationToken);

    // Why a send of x followed by `return;` is a pass-up: an endpoint answers a received result by sending it (Send.ResultAsync(...x...),
    // ResultHttpStatusMapper.Answer(x), the endpoint bases' SendError(x, ct)) and returning, not by returning it. Since the flip a cancel skips
    // `if (x.IsFailure)` there, and the endpoint goes on as if x succeeded (FDW-7879: AssignUserRole grants a role). x itself has to be handed
    // over somewhere in the send's arguments; a read of x.FailureReason() is not x, so a branch that only sends a reason is not a pass-up.
    private static bool SendsThenReturns(StatementSyntax branch, string key, SemanticModel model, CancellationToken cancellationToken)
    {
        if (!EndsInBareReturn(branch))
        {
            return false;
        }

        foreach (var node in ResultDealing.Walk(branch))
        {
            if (node is InvocationExpressionSyntax call && IsSend(call, model, cancellationToken) && HandsOver(call, key))
            {
                return true;
            }
        }

        return false;
    }

    private static bool EndsInBareReturn(StatementSyntax branch) => branch switch
    {
        ReturnStatementSyntax { Expression: null } => true,
        BlockSyntax block => block.Statements.Count > 0 && block.Statements[block.Statements.Count - 1] is ReturnStatementSyntax { Expression: null },
        _ => false,
    };

    // A call on FastEndpoints' Send, a method whose name starts with Send (the endpoint bases' answer helpers), or a method of ResultHttpStatusMapper.
    private static bool IsSend(InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancellationToken)
    {
        if (call.Expression is MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "Send" } })
        {
            return true;
        }

        return model.GetSymbolInfo(call, cancellationToken).Symbol is IMethodSymbol method &&
               (method.Name.StartsWith("Send", StringComparison.Ordinal) ||
                string.Equals(method.ContainingType?.Name, "ResultHttpStatusMapper", StringComparison.Ordinal));
    }

    // Whether x itself is an argument of the call or of a call nested in its arguments.
    private static bool HandsOver(InvocationExpressionSyntax call, string key)
    {
        foreach (var node in ResultDealing.Walk(call.ArgumentList))
        {
            if (node is ArgumentSyntax argument && string.Equals(ResultGuards.Key(argument.Expression), key, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // Why the chain of else-ifs is climbed: the code after an inner if of the chain is the code after the outermost one.
    internal static bool LaterCodeDeals(IfStatementSyntax ifStatement, string key, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        StatementSyntax statement = ifStatement;
        while (statement.Parent is ElseClauseSyntax { Parent: IfStatementSyntax outer })
        {
            statement = outer;
        }

        return FollowingCodeDeals(statement, key, model, symbols, cancellationToken);
    }

    // Why the reading stops at an assignment: from there on the variable holds another result, so passing it up later passes up that one, not the
    // result the guard read (FDW-7349: `if (filled.IsFailure) return filled; filled = await Next(); if (filled.IsFailure) return filled;`).
    private static bool FollowingCodeDeals(StatementSyntax statement, string key, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        foreach (var later in Following(statement))
        {
            if (ResultStateGuards.Assigns(later, key))
            {
                return false;
            }

            if (ResultDealing.Deals(later, key, model, symbols, cancellationToken))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<StatementSyntax> Following(StatementSyntax statement)
    {
        var siblings = statement.Parent switch
        {
            BlockSyntax block => block.Statements,
            SwitchSectionSyntax section => section.Statements,
            _ => default,
        };

        var after = false;
        foreach (var sibling in siblings)
        {
            if (after)
            {
                yield return sibling;
            }
            else if (ReferenceEquals(sibling, statement))
            {
                after = true;
            }
        }
    }

    // The pick: list.First(r => r.IsFailure), or list.Where(r => r.IsFailure).First(), where the lambda's whole body is the read.
    private static InvocationExpressionSyntax? SelectorPick(MemberAccessExpressionSyntax access, string key, SemanticModel model, CancellationToken cancellationToken)
    {
        ExpressionSyntax body = access;
        while (body.Parent is ParenthesizedExpressionSyntax parenthesized)
        {
            body = parenthesized;
        }

        var parameter = body.Parent switch
        {
            SimpleLambdaExpressionSyntax simple when ReferenceEquals(simple.ExpressionBody, body) => simple.Parameter,
            ParenthesizedLambdaExpressionSyntax { ParameterList.Parameters.Count: 1 } parenthesizedLambda
                when ReferenceEquals(parenthesizedLambda.ExpressionBody, body) => parenthesizedLambda.ParameterList.Parameters[0],
            _ => null,
        };

        if (parameter is null ||
            !string.Equals(parameter.Identifier.ValueText, key, StringComparison.Ordinal) ||
            body.Parent!.Parent is not ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax call } } ||
            EnumerableMethod(call, model, cancellationToken) is not { } name)
        {
            return null;
        }

        if (Picks.Contains(name))
        {
            return call;
        }

        return string.Equals(name, "Where", StringComparison.Ordinal) &&
               call.Parent is MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax { ArgumentList.Arguments.Count: 0 } next } &&
               EnumerableMethod(next, model, cancellationToken) is { } nextName &&
               Picks.Contains(nextName)
            ? next
            : null;
    }

    private static string? EnumerableMethod(InvocationExpressionSyntax call, SemanticModel model, CancellationToken cancellationToken) =>
        model.GetSymbolInfo(call, cancellationToken).Symbol is IMethodSymbol method &&
        string.Equals(method.ContainingType?.ToDisplayString(), "System.Linq.Enumerable", StringComparison.Ordinal)
            ? method.Name
            : null;

    // Why a local is followed to the code after it: `var failed = all.First(r => r.IsFailure); return failed;` passes the pick up as surely as
    // returning it in place.
    private static bool PickIsPassedUp(ExpressionSyntax pick, SemanticModel model, ResultCodeSymbols symbols, CancellationToken cancellationToken)
    {
        var current = pick;
        while (current.Parent is ParenthesizedExpressionSyntax or ConditionalExpressionSyntax &&
               current.Parent is ExpressionSyntax parent &&
               !(parent is ConditionalExpressionSyntax arm && ReferenceEquals(arm.Condition, current)))
        {
            current = parent;
        }

        var key = ResultGuards.Key(current);
        switch (current.Parent)
        {
            case ReturnStatementSyntax:
            case ArrowExpressionClauseSyntax:
                return true;
            case MemberAccessExpressionSyntax { Parent: InvocationExpressionSyntax converted } receiver when ReferenceEquals(receiver.Expression, current):
                return ResultDealing.IsDeal(converted, key, model, symbols, cancellationToken);
            case ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax taker } }:
                return ResultDealing.IsDeal(taker, key, model, symbols, cancellationToken);
            case EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax declarator } when
                declarator.Parent?.Parent is LocalDeclarationStatementSyntax declaration:
                return FollowingCodeDeals(declaration, declarator.Identifier.ValueText, model, symbols, cancellationToken);
            default:
                return false;
        }
    }
}

using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.Analyzers;

/// <summary>
/// Whether a read of a result is guarded by a check that the result succeeded or failed: FDW057 asks it for
/// <c>result.FailureReason()</c>, which a success does not have.
/// </summary>
/// <remarks>
/// <para>
/// Why "implies when true" and "implies when false": a branch is guarded by what its condition proves. The then-branch
/// of <c>if (!r.IsSuccess || r.Value is null)</c> does not prove a failure (r may have succeeded with no value), while
/// the code after <c>if (!r.IsSuccess || r.Value is null) return;</c> does prove a success. An OR proves a state
/// when true only if both sides prove it, and when false if either side does; AND is the reverse; <c>!</c> swaps them.
/// </para>
/// <para>
/// The checks are syntactic and match the receiver by its text, as they always have (FDW-3580). The one exception that needs the
/// model is the result a Process method of a result type is handed, which is a failure by how it is reached.
/// </para>
/// </remarks>
internal static class ResultGuards
{
    /// <summary>
    /// Whether <paramref name="access"/>, a read of the result named <paramref name="receiver"/>, only runs when the
    /// result's IsSuccess is <paramref name="success"/>.
    /// </summary>
    public static bool IsGuarded(SyntaxNode access, string receiver, bool success) =>
        IsInsideIf(access, receiver, success) ||
        HasPriorEarlyExit(access, receiver, success) ||
        IsInsideShortCircuit(access, receiver, success) ||
        IsInsideTernary(access, receiver, success);

    /// <summary>
    /// As <see cref="IsGuarded(SyntaxNode, string, bool)"/>, and a failure is also known where <paramref name="access"/> reads the
    /// result a Process method was handed: a dispatch through ResultTypes reaches an option's Process only with a failure
    /// (FDW-5476), so inside it the first parameter is a failure without any check.
    /// </summary>
    public static bool IsGuarded(SyntaxNode access, string receiver, bool success, SemanticModel model) =>
        IsGuarded(access, receiver, success) || (!success && IsReceivedByProcess(access, receiver, model));

    /// <summary>A normalized key for an expression, for matching a read to its check.</summary>
    public static string Key(ExpressionSyntax expression) =>
        expression is IdentifierNameSyntax identifier
            ? identifier.Identifier.Text
            : expression.ToString().Replace(" ", string.Empty);

    /// <summary>Whether <paramref name="condition"/> being true proves the result's IsSuccess is <paramref name="success"/>.</summary>
    public static bool ProvesWhenTrue(ExpressionSyntax condition, string receiver, bool success) => condition switch
    {
        ParenthesizedExpressionSyntax parens => ProvesWhenTrue(parens.Expression, receiver, success),
        PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalNotExpression } not => ProvesWhenFalse(not.Operand, receiver, success),
        BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.LogicalAndExpression) =>
            ProvesWhenTrue(binary.Left, receiver, success) || ProvesWhenTrue(binary.Right, receiver, success),
        BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.LogicalOrExpression) =>
            ProvesWhenTrue(binary.Left, receiver, success) && ProvesWhenTrue(binary.Right, receiver, success),
        _ => Atom(condition, receiver, outcome: true) == success,
    };

    /// <summary>Whether <paramref name="condition"/> being false proves the result's IsSuccess is <paramref name="success"/>.</summary>
    public static bool ProvesWhenFalse(ExpressionSyntax condition, string receiver, bool success) => condition switch
    {
        ParenthesizedExpressionSyntax parens => ProvesWhenFalse(parens.Expression, receiver, success),
        PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalNotExpression } not => ProvesWhenTrue(not.Operand, receiver, success),
        BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.LogicalOrExpression) =>
            ProvesWhenFalse(binary.Left, receiver, success) || ProvesWhenFalse(binary.Right, receiver, success),
        BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.LogicalAndExpression) =>
            ProvesWhenFalse(binary.Left, receiver, success) && ProvesWhenFalse(binary.Right, receiver, success),
        _ => Atom(condition, receiver, outcome: false) == success,
    };

    /// <summary>
    /// What a single check of the receiver proves about its IsSuccess when the check is <paramref name="outcome"/>: <see langword="true"/> for
    /// a success, <see langword="false"/> for a failure, <see langword="null"/> when it proves neither or is not a check of the receiver.
    /// </summary>
    /// <remarks>
    /// Why the two directions differ (FDW-7824): a success check (IsSuccess, is { IsSuccess: ... }) proves a success when it
    /// holds and a failure when it does not, as this two-state reading always has. A failure check (IsFailure, Error,
    /// is { IsFailure: ... }) proves a failure when it holds, and when it does not it proves only "not a failure": a cancel is not a failure, so
    /// it is no proof of a success. Read as one, `if (x.IsFailure) return; x.Value` let a cancel be read as a success.
    /// </remarks>
    private static bool? Atom(ExpressionSyntax condition, string receiver, bool outcome)
    {
        if (condition is MemberAccessExpressionSyntax member &&
            string.Equals(Key(member.Expression), receiver, StringComparison.Ordinal))
        {
            return Check(member.Name.Identifier.Text, outcome);
        }

        // Why a union's HasSucceeded reads as IsSuccess (FDW-8212): it is true for a success and
        // false for a failure, a cancel or a None its value type cannot hold null for, none of which throws for FailureReason().
        if (condition is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.Text: "HasSucceeded" } succeeded } &&
            string.Equals(Key(succeeded.Expression), receiver, StringComparison.Ordinal))
        {
            return Check("IsSuccess", outcome);
        }

        return condition is IsPatternExpressionSyntax pattern &&
               string.Equals(Key(pattern.Expression), receiver, StringComparison.Ordinal)
            ? PatternAtom(pattern.Pattern, outcome)
            : null;
    }

    // What `property == value` proves about IsSuccess: a success check its value; a failure check a failure when it holds, nothing when not.
    private static bool? Check(string property, bool value) => property switch
    {
        "IsSuccess" => value,
        "IsFailure" or "Error" => value ? false : null,
        _ => null,
    };

    // The first true/false constant of IsSuccess or IsFailure decides, as before; a pattern that does not hold means that property is the other
    // constant.
    private static bool? PatternAtom(PatternSyntax pattern, bool outcome)
    {
        if (pattern is not RecursivePatternSyntax { PropertyPatternClause: { } clause })
            return null;

        foreach (var sub in clause.Subpatterns)
        {
            if (sub.NameColon is null || sub.Pattern is not ConstantPatternSyntax constant)
                continue;

            var isTrue = constant.Expression.IsKind(SyntaxKind.TrueLiteralExpression);
            var isFalse = constant.Expression.IsKind(SyntaxKind.FalseLiteralExpression);
            if (!isTrue && !isFalse)
                continue;

            var name = sub.NameColon.Name.Identifier.Text;
            if (name is "IsSuccess" or "IsFailure")
                return Check(name, outcome ? isTrue : !isTrue);
        }

        return null;
    }

    // Why the method itself: a lambda or local function inside Process runs on its own terms, and what it reads is not known to be
    // the failure the method was handed.
    private static bool IsReceivedByProcess(SyntaxNode access, string receiver, SemanticModel model)
    {
        foreach (var ancestor in access.Ancestors())
        {
            if (ancestor is LocalFunctionStatementSyntax or AnonymousFunctionExpressionSyntax)
            {
                return false;
            }

            if (ancestor is MethodDeclarationSyntax declaration)
            {
                return model.GetDeclaredSymbol(declaration) is { Parameters.Length: > 0 } method &&
                       ResultCodeSymbols.For(model.Compilation).IsProcess(method) &&
                       string.Equals(method.Parameters[0].Name, receiver, StringComparison.Ordinal);
            }
        }

        return false;
    }

    private static bool IsInsideIf(SyntaxNode access, string receiver, bool success)
    {
        for (var current = access.Parent; current != null; current = current.Parent)
        {
            if (current is not IfStatementSyntax ifStatement)
                continue;

            if (IsDescendantOf(access, ifStatement.Statement) && ProvesWhenTrue(ifStatement.Condition, receiver, success))
                return true;

            if (ifStatement.Else != null && IsDescendantOf(access, ifStatement.Else.Statement) &&
                ProvesWhenFalse(ifStatement.Condition, receiver, success))
                return true;
        }

        return false;
    }

    /// <summary>An earlier <c>if (...) return;</c> in an enclosing block whose condition, once false, proves the state.</summary>
    private static bool HasPriorEarlyExit(SyntaxNode access, string receiver, bool success)
    {
        for (var current = access; current != null; current = current.Parent)
        {
            if (current is not StatementSyntax statement || current.Parent is not BlockSyntax block)
                continue;

            foreach (var sibling in block.Statements)
            {
                if (sibling.SpanStart >= statement.SpanStart)
                    break;

                if (sibling is IfStatementSyntax ifStatement &&
                    ProvesWhenFalse(ifStatement.Condition, receiver, success) &&
                    EndsInExit(ifStatement.Statement))
                    return true;
            }
        }

        return false;
    }

    /// <summary>The right operand of <c>a &amp;&amp; b</c> runs when a is true; of <c>a || b</c>, when a is false.</summary>
    private static bool IsInsideShortCircuit(SyntaxNode access, string receiver, bool success)
    {
        for (var current = access; current != null; current = current.Parent)
        {
            if (current.Parent is not BinaryExpressionSyntax binary || !IsDescendantOf(access, binary.Right))
                continue;

            if (binary.IsKind(SyntaxKind.LogicalAndExpression) && ProvesWhenTrue(binary.Left, receiver, success))
                return true;

            if (binary.IsKind(SyntaxKind.LogicalOrExpression) && ProvesWhenFalse(binary.Left, receiver, success))
                return true;
        }

        return false;
    }

    private static bool IsInsideTernary(SyntaxNode access, string receiver, bool success)
    {
        for (var current = access; current != null; current = current.Parent)
        {
            if (current.Parent is not ConditionalExpressionSyntax ternary)
                continue;

            if (IsDescendantOf(access, ternary.WhenTrue) && ProvesWhenTrue(ternary.Condition, receiver, success))
                return true;

            if (IsDescendantOf(access, ternary.WhenFalse) && ProvesWhenFalse(ternary.Condition, receiver, success))
                return true;
        }

        return false;
    }

    // Why yield break counts: in an iterator it ends the sequence as return ends a method. yield return does not exit.
    public static bool EndsInExit(StatementSyntax statement)
    {
        var last = statement is BlockSyntax { Statements.Count: > 0 } block
            ? block.Statements[block.Statements.Count - 1]
            : statement;

        return last is ReturnStatementSyntax or ThrowStatementSyntax or ContinueStatementSyntax or BreakStatementSyntax ||
               last.IsKind(SyntaxKind.YieldBreakStatement);
    }

    private static bool IsDescendantOf(SyntaxNode node, SyntaxNode? ancestor)
    {
        if (ancestor == null)
            return false;

        for (var current = node; current != null; current = current.Parent)
        {
            if (ReferenceEquals(current, ancestor))
                return true;
        }

        return false;
    }
}

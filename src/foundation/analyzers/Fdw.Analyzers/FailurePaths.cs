using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.Analyzers;

/// <summary>
/// The branches a failed result can enter (FDW-10742): FDW064 asks it, so that <c>if (!r.HasSucceeded(out var v) || v is null)</c> is a failure
/// branch of <c>r</c> although the condition does not prove a failure.
/// </summary>
/// <remarks>
/// Why apart from <see cref="ResultGuards"/>: that class says what a condition proves about a result, for the rules that ask whether a read is safe.
/// This one says what a condition is when the result failed, for the rule that asks where the failure goes.
/// </remarks>
internal static class FailurePaths
{
    /// <summary>Whether a failure of <paramref name="key"/> can enter the branch that <paramref name="condition"/> selects.</summary>
    /// <param name="condition">The condition of an <c>if</c> or a conditional expression.</param>
    /// <param name="key">The received result.</param>
    /// <param name="whenTrue">Which branch: the one for a true condition, or the one for a false condition.</param>
    /// <param name="scope">The block that declares the received result.</param>
    /// <returns><see langword="false"/> as well when the condition does not check the result, or when the failure left before it.</returns>
    public static bool Enters(ExpressionSyntax condition, string key, bool whenTrue, BlockSyntax scope) =>
        Checks(condition, key) && WhenFailed(condition, key) != !whenTrue && Reaches(condition, key, scope);

    // What the condition is when the result failed: null when it also turns on something else.
    private static bool? WhenFailed(ExpressionSyntax condition, string key) => condition switch
    {
        ParenthesizedExpressionSyntax parens => WhenFailed(parens.Expression, key),
        PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalNotExpression } not => !WhenFailed(not.Operand, key),
        BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.LogicalAndExpression) => WhenFailed(binary.Left, key) & WhenFailed(binary.Right, key),
        BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.LogicalOrExpression) => WhenFailed(binary.Left, key) | WhenFailed(binary.Right, key),
        _ => Check(condition, key),
    };

    private static bool Checks(ExpressionSyntax condition, string key) => condition switch
    {
        ParenthesizedExpressionSyntax parens => Checks(parens.Expression, key),
        PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.LogicalNotExpression } not => Checks(not.Operand, key),
        BinaryExpressionSyntax binary when binary.IsKind(SyntaxKind.LogicalAndExpression) || binary.IsKind(SyntaxKind.LogicalOrExpression) =>
            Checks(binary.Left, key) || Checks(binary.Right, key),
        _ => Name(condition, key) is "HasSucceeded" or "IsSuccess" or "IsFailure" or "Error",
    };

    private static bool? Check(ExpressionSyntax condition, string key) => Name(condition, key) switch
    {
        "HasSucceeded" or "IsSuccess" or "IsCancelled" or "IsNone" => false,
        "IsFailure" or "Error" => true,
        _ => null,
    };

    private static string? Name(ExpressionSyntax condition, string key)
    {
        var read = condition is InvocationExpressionSyntax call ? call.Expression : condition;
        return read is MemberAccessExpressionSyntax member && string.Equals(ResultGuards.Key(member.Expression), key, StringComparison.Ordinal)
            ? member.Name.Identifier.ValueText
            : null;
    }

    // Outwards to the block that declares the result: a branch only a success takes, or an earlier check that every failure left through, keeps the
    // failure from here.
    private static bool Reaches(SyntaxNode node, string key, BlockSyntax scope)
    {
        for (var current = node; !ReferenceEquals(current, scope) && current.Parent is { } parent; current = parent)
        {
            var taken = parent switch
            {
                IfStatementSyntax check when ReferenceEquals(check.Statement, current) => WhenFailed(check.Condition, key),
                ElseClauseSyntax { Parent: IfStatementSyntax check } => !WhenFailed(check.Condition, key),
                ConditionalExpressionSyntax choice when ReferenceEquals(choice.WhenTrue, current) => WhenFailed(choice.Condition, key),
                ConditionalExpressionSyntax choice when ReferenceEquals(choice.WhenFalse, current) => !WhenFailed(choice.Condition, key),
                _ => null,
            };

            if (taken == false || (parent is BlockSyntax block && LeftBefore(block, current, key)))
            {
                return false;
            }
        }

        return true;
    }

    private static bool LeftBefore(BlockSyntax block, SyntaxNode statement, string key)
    {
        foreach (var earlier in block.Statements)
        {
            if (earlier.SpanStart >= statement.SpanStart)
            {
                return false;
            }

            if (earlier is IfStatementSyntax check && WhenFailed(check.Condition, key) == true && ResultGuards.EndsInExit(check.Statement))
            {
                return true;
            }
        }

        return false;
    }
}

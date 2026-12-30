using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.Analyzers;

/// <summary>
/// FDW086 (FDW-8859): a method answers <c>x.WithoutValue()</c> on the path where x gave no value. <c>WithoutValue</c> makes a None a success, so the
/// method says that its work is done when it stopped for want of the value. <c>x.PassUp()</c> answers a failure there.
/// </summary>
/// <remarks>
/// <para>
/// The path is the branch of an <c>if</c> or a conditional expression taken when <c>x.HasSucceeded(out ...)</c> or <c>x.IsSuccess</c> is false:
/// <c>if (!x.HasSucceeded(out var v) || v is null) return x.WithoutValue();</c>, <c>x.IsSuccess ? Result.Succeeded() : x.WithoutValue()</c>. A check
/// nearer to it that leaves a None out (<c>x.IsFailure</c>, <c>x.IsCancelled</c>, or <c>!x.IsNone</c>) ends the search, and nothing is reported.
/// </para>
/// <para>
/// Only an answer is reported: what a <c>return</c>, an expression body or a lambda gives, through a conditional expression or
/// <c>Task.FromResult</c>. A result handed to another method is not, because that method may have its own failure for a read that gave nothing.
/// The rule reads one branch, not the statements before it: <c>if (x.HasSucceeded(out _)) return ...; return x.WithoutValue();</c> is not seen. A
/// test project is not read.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class NoneAnsweredAsSuccessAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Diagnostic ID for a missing value answered as a success.
    /// </summary>
    public const string DiagnosticId = "FDW086";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "A missing value is answered as a success",
        "'{0}.WithoutValue()' is answered where '{0}' gave no value, and it makes a None a success: use {0}.PassUp()",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "WithoutValue() is for finished work: it gives a success for a None. On the path where HasSucceeded or IsSuccess is false, a None says that the value the method required is not there, so the method would answer that it did its work. PassUp() passes a failure or a cancel up as it is and answers a None as a failure. Where a None means that there is nothing to do, check IsNone and answer a success.");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(StartCompilation);
    }

    private static void StartCompilation(CompilationStartAnalysisContext context)
    {
        if (IsTestProject(context.Compilation.AssemblyName) || context.Compilation.GetTypeByMetadataName("Fdw.Results.Result`1") is not { } result)
            return;

        context.RegisterSyntaxNodeAction(node => Analyze(node, result), SyntaxKind.InvocationExpression);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, INamedTypeSymbol result)
    {
        var call = (InvocationExpressionSyntax)context.Node;
        if (call.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "WithoutValue" } access ||
            !IsAnswer(call) ||
            !ReachedByNone(call, ResultGuards.Key(access.Expression)) ||
            context.SemanticModel.GetSymbolInfo(call, context.CancellationToken).Symbol is not IMethodSymbol method ||
            !SymbolEqualityComparer.Default.Equals(method.ContainingType.OriginalDefinition, result))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rule, access.Name.GetLocation(), access.Expression.ToString()));
    }

    // What the method or the lambda gives back, through parentheses, a conditional expression's arms and Task.FromResult.
    private static bool IsAnswer(ExpressionSyntax expression)
    {
        SyntaxNode current = expression;
        while (current.Parent is { } parent)
        {
            switch (parent)
            {
                case ReturnStatementSyntax or ArrowExpressionClauseSyntax or LambdaExpressionSyntax:
                    return true;
                case ParenthesizedExpressionSyntax:
                case ConditionalExpressionSyntax conditional when conditional.Condition != current:
                case ArgumentSyntax { Parent.Parent: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "FromResult" } } }:
                case ArgumentListSyntax:
                case InvocationExpressionSyntax:
                    current = parent;
                    break;
                default:
                    return false;
            }
        }

        return false;
    }

    // The nearest check of the receiver decides: one that a None fails leads here, and one that leaves a None out does not.
    private static bool ReachedByNone(SyntaxNode node, string receiver)
    {
        for (var current = node; current.Parent is { } parent and not (MemberDeclarationSyntax or AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax); current = parent)
        {
            var (condition, whenTrue) = parent switch
            {
                IfStatementSyntax guard when guard.Statement == current => (guard.Condition, true),
                IfStatementSyntax guard when guard.Else == current => (guard.Condition, false),
                ConditionalExpressionSyntax choice when choice.WhenTrue == current => (choice.Condition, true),
                ConditionalExpressionSyntax choice when choice.WhenFalse == current => (choice.Condition, false),
                _ => ((ExpressionSyntax?)null, false),
            };
            if (condition is null)
                continue;

            if (LeavesNoneOut(condition, receiver, whenTrue))
                return false;

            if (LetsNoneIn(condition, receiver, whenTrue))
                return true;
        }

        return false;
    }

    // One of the ways into the branch is that the receiver did not succeed: an operand of || on the true branch, an operand of && on the false one.
    private static bool LetsNoneIn(ExpressionSyntax condition, string receiver, bool whenTrue)
    {
        condition = Bare(condition);
        if (condition is BinaryExpressionSyntax binary && binary.IsKind(whenTrue ? SyntaxKind.LogicalOrExpression : SyntaxKind.LogicalAndExpression))
            return LetsNoneIn(binary.Left, receiver, whenTrue) || LetsNoneIn(binary.Right, receiver, whenTrue);

        return condition is PrefixUnaryExpressionSyntax not && not.IsKind(SyntaxKind.LogicalNotExpression)
            ? LetsNoneIn(not.Operand, receiver, !whenTrue)
            : !whenTrue && Checks(condition, receiver, "HasSucceeded", "IsSuccess");
    }

    // Every way into the branch leaves a None out: each operand of || on the true branch, or any operand of &&.
    private static bool LeavesNoneOut(ExpressionSyntax condition, string receiver, bool whenTrue)
    {
        condition = Bare(condition);
        if (condition is BinaryExpressionSyntax binary && (binary.IsKind(SyntaxKind.LogicalOrExpression) || binary.IsKind(SyntaxKind.LogicalAndExpression)))
        {
            var left = LeavesNoneOut(binary.Left, receiver, whenTrue);
            var right = LeavesNoneOut(binary.Right, receiver, whenTrue);
            return binary.IsKind(whenTrue ? SyntaxKind.LogicalOrExpression : SyntaxKind.LogicalAndExpression) ? left && right : left || right;
        }

        if (condition is PrefixUnaryExpressionSyntax not && not.IsKind(SyntaxKind.LogicalNotExpression))
            return LeavesNoneOut(not.Operand, receiver, !whenTrue);

        return whenTrue ? Checks(condition, receiver, "IsFailure", "IsCancelled", "IsSuccess") : Checks(condition, receiver, "IsNone");
    }

    // x.IsSuccess, or x.HasSucceeded(out ...).
    private static bool Checks(ExpressionSyntax condition, string receiver, params string[] members)
    {
        var check = condition is InvocationExpressionSyntax call ? call.Expression : condition;
        return check is MemberAccessExpressionSyntax access &&
               Array.IndexOf(members, access.Name.Identifier.ValueText) >= 0 &&
               string.Equals(ResultGuards.Key(access.Expression), receiver, StringComparison.Ordinal);
    }

    private static ExpressionSyntax Bare(ExpressionSyntax expression)
    {
        while (expression is ParenthesizedExpressionSyntax inner)
            expression = inner.Expression;

        return expression;
    }

    private static bool IsTestProject(string? assemblyName) =>
        assemblyName is not null &&
        (assemblyName.EndsWith(".Tests", StringComparison.OrdinalIgnoreCase) ||
         assemblyName.EndsWith(".Test", StringComparison.OrdinalIgnoreCase) ||
         assemblyName.IndexOf(".Tests.", StringComparison.OrdinalIgnoreCase) >= 0 ||
         assemblyName.IndexOf(".Test.", StringComparison.OrdinalIgnoreCase) >= 0);
}

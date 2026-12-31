using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.Analyzers;

/// <summary>
/// FDW075 (FDW-7885): a received cancel is answered as a success, or let down the success path. FDW074's mirror: a cancel is neither a success nor a
/// failure (FDW-6067), so code that answers a cancel of a received result with a Success, or goes on as if it succeeded, turns the cancel into a success.
/// </summary>
/// <remarks>
/// <para>Three shapes, read with three states as FDW070 and FDW074 read them:</para>
/// <list type="bullet">
/// <item><description>A <c>Succeeded(...)</c> built where a cancel of a checked result can arrive: the arm of
/// <c>x.IsFailure ? Failure(..) : Success()</c>, or <c>return Success(..)</c> after <c>if (x.IsFailure) { ...return; }</c>. The reading is
/// <see cref="CancelRebuild.CancelReaching"/>, FDW074's, with its exemptions: a null test is not a check, a call in the right of <c>&amp;&amp;</c> does not
/// exist where the left is false, and the code's own stop is deliberate.</description></item>
/// <item><description>An arm a cancel takes while the other passes x up: <c>loaded.IsFailure || stageKey is null ? loaded : await Sweep()</c>, read by
/// <see cref="CancelRebuild.ArmACancelTakes"/>. An arm that passes up another result the condition checks is the code's choice and is left alone.</description></item>
/// <item><description>An exit a cancel skips: <c>if (check of x) { ... exit }</c> that takes no cancel of x, followed by code a cancel of x reaches
/// (<c>if (load.IsFailure) { log; return; } Sweep();</c>), read by <see cref="CancelRebuild.ExitACancelSkips"/>. An exit behind <c>x.IsFailure</c>
/// that passes x up is FDW072's.</description></item>
/// </list>
/// <para>
/// A path that is meant to be the same for a cancel states it: an <c>IsCancelled</c> check, or the cancel pass-up guard
/// (<c>if (x.IsCancelled) return x;</c>), which the code fix writes. A test project and Fdw.Results are not read, as FDW074
/// does not read them.
/// </para>
/// <para>
/// The rule ships disabled, like FDW074. FDW-6067's domains switch it on in <c>public/.editorconfig</c> once its whole-solution list is fixed.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CancelTakenAsSuccessAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Diagnostic ID for a received cancel answered as a success or let down the success path.
    /// </summary>
    public const string DiagnosticId = "FDW075";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "A received cancel is answered as a success or let down the success path",
        "{0}",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: false,
        description: "A cancelled result is neither a success nor a failure. A Success built where a cancel of a received result can arrive, or an exit a cancel skips so that it goes on down the success path, turns the cancel into a success. Pass the received result up first with the cancel pass-up guard, or state the cancel's path with an IsCancelled check.");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeSuccess, SyntaxKind.InvocationExpression);
        context.RegisterSyntaxNodeAction(AnalyzeExit, SyntaxKind.IfStatement);
        context.RegisterSyntaxNodeAction(AnalyzeArm, SyntaxKind.ConditionalExpression);
    }

    private static void AnalyzeSuccess(SyntaxNodeAnalysisContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        if (IsExempt(context))
        {
            return;
        }

        var symbols = ResultCodeSymbols.For(context.SemanticModel.Compilation);
        // Why Succeeded and NoValue too (FDW-8864): they are the unions' new successes (CancelRebuild.IsNewSuccess), and this name test runs first.
        if (invocation.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "Success" or "Succeeded" or "NoValue" })
        {
            // A helper in the same file that is handed the result and answers its cancel with a success (FDW-7870).
            if (invocation.ArgumentList.Arguments.Count > 0 &&
                HandedCancel.Rebuilt(invocation, context.SemanticModel, symbols, context.CancellationToken) is (var handed, HandedCancelAnswer.RebuildsAsSuccess))
            {
                var handedName = ResultGuards.Key(handed);
                context.ReportDiagnostic(Diagnostic.Create(
                    Rule,
                    invocation.GetLocation(),
                    "A cancel of '" + handedName + "' is handed to this helper, which answers it with a success: " + Fix(handedName)));
            }

            return;
        }

        if (!CancelRebuild.IsNewSuccess(invocation, context.SemanticModel, symbols, context.CancellationToken) ||
            CancelRebuild.CancelReaching(invocation, context.SemanticModel, symbols, context.CancellationToken) is not { } received)
        {
            return;
        }

        var name = ResultGuards.Key(received);
        context.ReportDiagnostic(Diagnostic.Create(
            Rule,
            invocation.GetLocation(),
            "A cancel of '" + name + "' reaches this success and becomes a success: " + Fix(name)));
    }

    private static void AnalyzeExit(SyntaxNodeAnalysisContext context)
    {
        var ifStatement = (IfStatementSyntax)context.Node;
        if (IsExempt(context))
        {
            return;
        }

        var symbols = ResultCodeSymbols.For(context.SemanticModel.Compilation);
        if (CancelRebuild.ExitACancelSkips(ifStatement, context.SemanticModel, symbols, context.CancellationToken) is { } received)
        {
            var name = ResultGuards.Key(received);
            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                ifStatement.Condition.GetLocation(),
                "A cancel of '" + name + "' skips this exit and goes on down the success path: " + Fix(name)));
            return;
        }

        // FDW-7870: the form with no exit, where the branch is the only thing done with the result.
        if (CancelRebuild.ActACancelSkips(ifStatement, context.SemanticModel, symbols, context.CancellationToken) is { } skipped)
        {
            var name = ResultGuards.Key(skipped);
            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                ifStatement.Condition.GetLocation(),
                "A cancel of '" + name + "' skips what this check does with it, the only thing done with '" + name + "', and goes on as if it succeeded: check !" +
                name + ".IsSuccess, or " + Fix(name)));
        }
    }

    private static void AnalyzeArm(SyntaxNodeAnalysisContext context)
    {
        var conditional = (ConditionalExpressionSyntax)context.Node;
        if (IsExempt(context))
        {
            return;
        }

        var symbols = ResultCodeSymbols.For(context.SemanticModel.Compilation);
        if (CancelRebuild.ArmACancelTakes(conditional, context.SemanticModel, symbols, context.CancellationToken) is not (var arm, var received))
        {
            return;
        }

        var name = ResultGuards.Key(received);
        context.ReportDiagnostic(Diagnostic.Create(
            Rule,
            arm.GetLocation(),
            "A cancel of '" + name + "' takes this arm, while the other passes '" + name + "' up, and goes on as if it succeeded: " + Fix(name)));
    }

    private static string Fix(string name) =>
        "pass '" + name + "' up first with 'if (" + name + ".IsCancelled) return " + name + ";' (PassUp or WithoutValue where the types differ), or state its path with an IsCancelled check";

    private static bool IsExempt(SyntaxNodeAnalysisContext context) => IsTestProject(context) || IsResultsNamespace(context);

    // Why the same exemption as FDW074: the result types' own code builds results where it made them.
    private static bool IsResultsNamespace(SyntaxNodeAnalysisContext context) =>
        context.ContainingSymbol?.ContainingNamespace?.ToDisplayString() is { } name && name.StartsWith("Fdw.Results", StringComparison.Ordinal);

    private static bool IsTestProject(SyntaxNodeAnalysisContext context)
    {
        var assemblyName = context.SemanticModel.Compilation.AssemblyName;
        return assemblyName is not null &&
               (assemblyName.EndsWith(".Tests", StringComparison.OrdinalIgnoreCase) ||
                assemblyName.EndsWith(".Test", StringComparison.OrdinalIgnoreCase) ||
                assemblyName.IndexOf(".Tests.", StringComparison.OrdinalIgnoreCase) >= 0 ||
                assemblyName.IndexOf(".Test.", StringComparison.OrdinalIgnoreCase) >= 0);
    }
}

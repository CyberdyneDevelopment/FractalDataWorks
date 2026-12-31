using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.Analyzers;

/// <summary>
/// FDW074 (FDW-7824): a received result a cancel can reach is rebuilt as a new failure, as in <c>if (!x.IsSuccess) return Failure(Log.Y(...));</c>,
/// <c>if (!x.IsSuccess || x.Value is null) return Failure(...);</c> or the other path of <c>if (x.IsSuccess)</c>. A cancel is not a failure
/// (FDW-6067), so that branch turns a cancel into a failure; the cancel goes up whole instead (the cancel pass-up guard first).
/// </summary>
/// <remarks>
/// <para>
/// The reading is <see cref="CancelRebuild"/>'s: a <c>Failure.From(...)</c> built where, by the checks around it read with three
/// states as FDW070 reads them, a cancel of a checked result can arrive. Passing the result up (<c>PassUp</c>, <c>WithoutValue</c>, <c>Caused</c>, <c>Chain</c>) is not
/// a new failure and is never reported, nor is a failure behind a check that excludes a cancel (<c>x.IsFailure</c>, the cancel pass-up guard).
/// A test project and Fdw.Results are not read, as FDW070 does not read them.
/// </para>
/// <para>
/// The rule ships disabled. FDW-6067 listed it over the whole solution, fixed the sites, and switched it on in <c>public/.editorconfig</c>, in
/// every section where FDW070 is an error.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CancelRebuiltAsFailureAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Diagnostic ID for a received cancel rebuilt as a new failure.
    /// </summary>
    public const string DiagnosticId = "FDW074";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "A received result a cancel can reach is rebuilt as a new failure",
        "A cancel of '{0}' reaches this new failure and becomes a failure: pass '{0}' up first with 'if ({0}.IsCancelled) return {0};' (PassUp or WithoutValue where the types differ)",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: false,
        description: "A cancelled result is neither a success nor a failure. A new Failure built in a branch a cancel of a received result can reach turns the cancel into a failure. Pass the received result up whole in that case: the cancel pass-up guard first, or PassUp, WithoutValue, Caused or Chain of the result.");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.InvocationExpression);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        // Why every invocation with an argument or a receiver: besides a new Failure or a Chain, a call that hands a result to a helper in the same
        // file can rebuild its cancel there (FDW-7870).
        if ((invocation.ArgumentList.Arguments.Count == 0 && invocation.Expression is not MemberAccessExpressionSyntax) ||
            IsTestProject(context) ||
            IsResultsNamespace(context))
        {
            return;
        }

        var symbols = ResultCodeSymbols.For(context.SemanticModel.Compilation);
        if (CancelRebuild.FailureACancelReaches(invocation, context.SemanticModel, symbols, context.CancellationToken) is not { } received)
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rule, invocation.GetLocation(), ResultGuards.Key(received)));
    }

    // Why the same exemption as FDW070: the result types' own code builds failures where it made the result.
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

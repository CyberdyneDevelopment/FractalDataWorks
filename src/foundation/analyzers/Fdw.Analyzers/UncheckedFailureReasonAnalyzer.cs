using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.Analyzers;

/// <summary>
/// FDW057: <c>result.FailureReason()</c> is read only where the result is known to have failed: inside
/// <c>if (!result.IsSuccess)</c> or <c>if (result.IsFailure)</c>, in the else of <c>if (result.IsSuccess)</c>, after
/// <c>if (result.IsSuccess) return;</c>, on the right of <c>result.IsFailure &amp;&amp;</c> or <c>result.IsSuccess ||</c>,
/// or in the matching arm of a ternary. FailureReason throws on a success, as Value throws on a failure.
/// </summary>
/// <remarks>
/// The guard logic is in <see cref="ResultGuards"/> (FDW-3580).
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UncheckedFailureReasonAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Diagnostic ID for a failure reason read without a failure check.
    /// </summary>
    public const string DiagnosticId = "FDW057";

    private const string ExtensionsName = "Fdw.Results.FailureMessageExtensions";

    // The union readers keep the name (FDW-8212): a success throws for them, so their reads are checked the same way.
    private const string UnionReasonsName = "Fdw.Results.ResultReasons";

    private const string UnsuccessfulName = "Fdw.Results.Unsuccessful";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "FailureReason() read without a failure check",
        "'{0}.FailureReason()' is read where '{0}' may have succeeded: read it inside a check that it failed",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "FailureReason() throws on a successful result. Read it only where the result is known to have failed: in the branch of !result.IsSuccess or result.IsFailure, or after an early exit on result.IsSuccess.");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeInvocation, SyntaxKind.InvocationExpression);
    }

    /// <summary>
    /// The result <paramref name="invocation"/> reads the failure reason of, when it is a call to <c>FailureMessageExtensions.FailureReason</c>
    /// or to a union's <c>ResultReasons.FailureReason</c> (FDW-8212) outside Fdw.Results; <see langword="null"/> otherwise. FDW070 reads the same
    /// calls (FDW-6644).
    /// </summary>
    internal static ExpressionSyntax? FailureReasonReceiver(InvocationExpressionSyntax invocation, SyntaxNodeAnalysisContext context)
    {
        if (Receiver(invocation) is not { } receiver ||
            IsResultsNamespace(context) ||
            context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol method ||
            !string.Equals(method.Name, "FailureReason", StringComparison.Ordinal) ||
            !(string.Equals(method.ContainingType.ToDisplayString(), ExtensionsName, StringComparison.Ordinal) ||
              string.Equals(method.ContainingType.ToDisplayString(), UnionReasonsName, StringComparison.Ordinal)) ||
            IsReadOfUnsuccessful(method))
            return null;

        return receiver;
    }

    // Why the states as well (FDW-8212): FailureReason() throws only for a success, so a read no success reaches needs no other check. That
    // takes in a cancel check (`if (x.IsCancelled)`), which the two-state guards do not read as a failure check, so FDW064 still asks nothing
    // of a cancel's branch. A union's None is a success to the states, so a read under `x.IsNone` is
    // still reported; the move never writes one.
    // Why an Unsuccessful is skipped: it holds a failure or a cancel only, so its FailureReason() never throws and needs no check (FDW-8212).
    private static bool IsReadOfUnsuccessful(IMethodSymbol method) =>
        (method.ReducedFrom ?? method).Parameters is [{ } read, ..] &&
        string.Equals(read.Type.ToDisplayString(), UnsuccessfulName, StringComparison.Ordinal);

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        if (FailureReasonReceiver(invocation, context) is not { } receiver)
            return;

        var key = ResultGuards.Key(receiver);
        if (ResultGuards.IsGuarded(invocation, key, success: false, context.SemanticModel) ||
            (ResultStateGuards.At(invocation, key, context.SemanticModel, context.CancellationToken) & ResultStateGuards.Success) == 0)
            return;

        context.ReportDiagnostic(Diagnostic.Create(Rule, invocation.GetLocation(), key));
    }

    // Why Fdw.Results is skipped: the results' own members read FailureReason on this, guarded by a bare IsSuccess the
    // receiver-text match cannot pair.
    private static bool IsResultsNamespace(SyntaxNodeAnalysisContext context) =>
        context.ContainingSymbol?.ContainingNamespace?.ToDisplayString() is { } name &&
        name.StartsWith("Fdw.Results", StringComparison.Ordinal);

    /// <summary>The result read: <c>r</c> in <c>r.FailureReason()</c> or in <c>FailureMessageExtensions.FailureReason(r)</c>.</summary>
    private static ExpressionSyntax? Receiver(InvocationExpressionSyntax invocation) => invocation.Expression switch
    {
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: "FailureReason" } access when invocation.ArgumentList.Arguments.Count == 0 =>
            access.Expression,
        MemberAccessExpressionSyntax { Name.Identifier.ValueText: "FailureReason" } when invocation.ArgumentList.Arguments.Count == 1 =>
            invocation.ArgumentList.Arguments[0].Expression,
        _ => null,
    };
}

using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.Analyzers;

/// <summary>
/// FDW070 (FDW-6062): a check of a result lets a cancelled result through. It judges the code as Fdw.Results answers since a cancel is not a
/// failure (FDW-6067): <c>IsFailure</c> and <c>Error</c> are false for a cancel.
/// </summary>
/// <remarks>
/// <para>Three shapes are reported, each where a rule that reads two states accepts the code:</para>
/// <list type="bullet">
/// <item><description>A success branch that FDW013 accepts only through a later failure check (<c>if (r.IsSuccess) {...} if (r.IsFailure) return r;</c>): a cancel passes both, and nothing deals with it.</description></item>
/// <item><description>A read of <c>FailureReason()</c> that FDW057 accepts, behind a check a cancel passes (<c>if (!r.IsSuccess) ... r.FailureReason()</c>): it hands back the cancel's message as if it were a failure's reason (FDW-6644).</description></item>
/// <item><description>A dispatch <c>ResultTypes.ByCode(r.FailureResultCode())</c> that a cancel reaches: <c>FailureResultCode()</c> answers nothing for a cancel, so the dispatch finds no option and turns the cancel into a failure. The dispatch is keyed on <c>ResultCode()</c>, which answers a cancel's code too (FDW-6663).</description></item>
/// </list>
/// <para>
/// A read of <c>Value</c> behind a check a cancel passes (<c>if (r.IsFailure) return ...; ... r.Value</c>) was a fourth shape. Since FDW-7824 a false
/// failure check proves only "not a failure" in ResultGuards, and FDW082 reports every such read on a union.
/// </para>
/// <para>
/// What deals with a cancel: a check that is true for a cancel and never for a success, before the read or as the other path
/// (<c>!r.IsSuccess</c>, <c>r.IsCancelled</c>, <c>r is { IsSuccess: true }</c> on the success side), and passing it up (<c>return r</c>,
/// <c>PassUp</c>, <c>WithoutValue</c>, <c>Caused</c>, <c>Chain</c>, <c>WithDetails</c>, a dispatch by <c>ResultCode()</c>), all of which keep it a cancel.
/// A Value read is FDW082's, not this rule's.
/// </para>
/// <para>
/// The rule ships disabled. FDW-6067 ran it over the whole solution before <c>IsFailure</c> changed, and a domain switches it on in
/// <c>public/.editorconfig</c> with <c>dotnet_diagnostic.FDW070.severity = error</c> once its readers are reviewed.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CancelPassesCheckAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Diagnostic ID for a check that lets a cancelled result through.
    /// </summary>
    public const string DiagnosticId = "FDW070";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "A check of a result lets a cancelled result through",
        "{0}",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: false,
        description: "A cancelled result is neither a success nor a failure: IsFailure and Error are false for it. A success branch whose other path only a failure check handles, a FailureReason() read behind !IsSuccess, and a dispatch by FailureResultCode() each let a cancel through. Check IsSuccess or IsFailure, or IsCancelled as well, or pass the cancel up (a dispatch by ResultCode() passes it up).");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeSuccessBranch, SyntaxKind.IfStatement);
        context.RegisterSyntaxNodeAction(AnalyzeInvocation, SyntaxKind.InvocationExpression);
    }

    private static void AnalyzeSuccessBranch(SyntaxNodeAnalysisContext context)
    {
        var ifStatement = (IfStatementSyntax)context.Node;
        if (IsTestProject(context) || UnhandledFailurePathAnalyzer.CancelPassesOtherPath(ifStatement, context) is not { } receiver)
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            Rule,
            ifStatement.IfKeyword.GetLocation(),
            "A cancel of '" + receiver + "' is not a success and passes the later failure check, so nothing deals with it: check !" + receiver +
            ".IsSuccess, or IsCancelled as well, or pass it up"));
    }

    // Why the check without the model: FDW057 also accepts a read of the result a ResultTypes option's Process was handed, because a dispatch
    // by code reaches such an option only with a failure. A cancel dispatched by ResultCode() reaches CancelledResultType, which reads no reason,
    // so that read is not a cancel's way through (FDW-6644).
    private static void AnalyzeFailureReason(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation)
    {
        if (UncheckedFailureReasonAnalyzer.FailureReasonReceiver(invocation, context) is not { } read)
        {
            return;
        }

        var receiver = ResultGuards.Key(read);
        if (ResultGuards.IsGuarded(invocation, receiver, success: false) &&
            ResultStateGuards.AdmitsCancel(ResultStateGuards.At(invocation, receiver, cancellationToken: context.CancellationToken)))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                invocation.GetLocation(),
                "A cancel of '" + receiver + "' passes this check, and FailureReason() hands back its message as if it were a failure's reason: check IsFailure, or IsCancelled as well"));
        }
    }

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        if (IsTestProject(context))
        {
            return;
        }

        AnalyzeFailureReason(context, invocation);
        AnalyzeDispatch(context, invocation);
    }

    private static void AnalyzeDispatch(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation)
    {
        if (invocation.Expression is not MemberAccessExpressionSyntax { Name.Identifier.ValueText: "FailureResultCode" } read ||
            invocation.Parent is not ArgumentSyntax { Parent: ArgumentListSyntax { Parent: InvocationExpressionSyntax lookup } })
        {
            return;
        }

        var symbols = ResultCodeSymbols.For(context.SemanticModel.Compilation);
        if (symbols.Collection is null ||
            context.SemanticModel.GetSymbolInfo(lookup, context.CancellationToken).Symbol is not IMethodSymbol { Name: "ByCode" } byCode ||
            !SymbolEqualityComparer.Default.Equals(byCode.ContainingType, symbols.Collection) ||
            context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol failureCode ||
            failureCode.ReducedFrom is not { Parameters.Length: 1 } extension ||
            !symbols.IsUnion(extension.Parameters[0].Type))
        {
            return;
        }

        var receiver = ResultGuards.Key(read.Expression);
        if (ResultStateGuards.AdmitsCancel(ResultStateGuards.At(invocation, receiver, cancellationToken: context.CancellationToken)))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                Rule,
                invocation.GetLocation(),
                "A cancel of '" + receiver + "' reaches this dispatch, where FailureResultCode() answers nothing and no option handles it: pass the cancel up first, or dispatch it by ResultCode()"));
        }
    }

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

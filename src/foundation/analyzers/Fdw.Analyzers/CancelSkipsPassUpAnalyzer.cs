using System;
using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.Analyzers;

/// <summary>
/// FDW072 (FDW-7042): a result is passed up behind <c>x.IsFailure</c>, and the other path goes on without it. A cancel is not a failure
/// (FDW-6067), so <c>IsFailure</c> is false for it: it skips the pass-up and goes on as a success.
/// </summary>
/// <remarks>
/// <para>
/// The shapes are those <see cref="FailureGuardPassUp"/> reads: an <c>if</c> or a conditional expression whose <c>x.IsFailure</c> picks the
/// path that passes x up, and a selector <c>r =&gt; r.IsFailure</c> whose pick is passed up. The fix is <c>!x.IsSuccess</c>, which passes a
/// cancel up as well as a failure.
/// </para>
/// <para>
/// FDW070 reports a <c>Value</c> read that a cancel reaches behind the same guard; this rule reports the guard whether or not such a read
/// follows, because the guard is what the fix changes. A test project is not read, as FDW070 does not read one.
/// </para>
/// <para>
/// The rule ships disabled. FDW-7042's sweep runs its code fix over the solution, and then the folders where FDW070 is an error switch it on
/// in <c>public/.editorconfig</c>.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CancelSkipsPassUpAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Diagnostic ID for a result passed up behind <c>IsFailure</c>.
    /// </summary>
    public const string DiagnosticId = "FDW072";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        "A result is passed up behind IsFailure, which a cancel will skip",
        "{0}",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: false,
        description: "Once a cancel is not a failure (FDW-6067), IsFailure is false for it: a guard 'if (x.IsFailure) return x;' lets a cancel go on as a success, and a selector 'r => r.IsFailure' does not find it. Check !x.IsSuccess, which passes a cancel up as well. A branch that only logs, counts or reads FailureReason() keeps IsFailure.");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.SimpleMemberAccessExpression);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var access = (MemberAccessExpressionSyntax)context.Node;
        if (!string.Equals(access.Name.Identifier.ValueText, "IsFailure", StringComparison.Ordinal) || IsTestProject(context))
        {
            return;
        }

        var symbols = ResultCodeSymbols.For(context.SemanticModel.Compilation);
        if (!FailureGuardPassUp.IsResultIsFailure(access, context.SemanticModel, symbols, context.CancellationToken) ||
            FailureGuardPassUp.PassedUpPath(access, context.SemanticModel, symbols, context.CancellationToken) is null)
        {
            return;
        }

        var receiver = ResultGuards.Key(access.Expression);
        context.ReportDiagnostic(Diagnostic.Create(
            Rule,
            access.GetLocation(),
            FailureGuardPassUp.IsSelector(access)
                ? "'" + receiver + ".IsFailure' picks the result passed up, and once a cancel is not a failure it picks no cancel (First throws, FirstOrDefault gives null): pick by !" + receiver + ".IsSuccess"
                : "'" + receiver + ".IsFailure' guards the path that passes '" + receiver + "' up, and once a cancel is not a failure a cancel skips it and goes on as a success: check !" + receiver + ".IsSuccess"));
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

using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.Analyzers;

/// <summary>
/// Analyzer that detects when a new failure is made by extracting properties
/// from an existing result instead of using Chain() to preserve the full error chain.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class BrokenResultChainAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Diagnostic ID for broken result chain violation.
    /// </summary>
    public const string DiagnosticId = "FDW015";

    private const string Title = "Result chain broken — use PassUp, Caused or Chain to preserve context";
    private const string MessageFormat = "'{0}' copies properties from another result instead of passing it up (PassUp, WithoutValue, Caused or Chain) to preserve the full error chain";
    private const string Description = "Fdw convention: When propagating a failure from an inner result, use result.PassUp<T>() or result.WithoutValue() for another result type, result.Caused(message) to add a message, or result.Chain(code) to add a result code.";
    private const string Category = "Usage";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description);

    private static readonly ImmutableHashSet<string> ResultPropertyNames = ImmutableHashSet.Create(
        System.StringComparer.Ordinal,
        "Messages",
        "Code",
        "Details",
        "CurrentMessage");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterSyntaxNodeAction(AnalyzeInvocation, SyntaxKind.InvocationExpression);
    }

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context)
    {
        // Skip test projects
        if (IsTestProject(context))
            return;

        var invocation = (InvocationExpressionSyntax)context.Node;

        // Must be a member access expression (Failure.From(...))
        if (invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
            return;

        // Only a new failure: the unions' Failure.From (FDW-8868)
        if (!string.Equals(memberAccess.Name.Identifier.Text, "From", System.StringComparison.Ordinal) ||
            context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol methodSymbol ||
            !ResultCodeSymbols.For(context.SemanticModel.Compilation).IsUnionFailureFactory(methodSymbol))
        {
            return;
        }

        // Inspect each argument for member access on a result
        var arguments = invocation.ArgumentList.Arguments;
        if (arguments.Count == 0)
            return;

        foreach (var argument in arguments)
        {
            var expression = argument.Expression;

            if (IsResultPropertyExtraction(expression, context))
            {
                var diagnostic = Diagnostic.Create(
                    Rule,
                    invocation.GetLocation(),
                    "Failure.From");

                context.ReportDiagnostic(diagnostic);
                return;
            }
        }
    }

    /// <summary>
    /// Determines whether the given expression extracts a property from a result.
    /// Handles direct member access (result.Messages) and chained invocations (result.Messages.ToArray()).
    /// </summary>
    private static bool IsResultPropertyExtraction(ExpressionSyntax expression, SyntaxNodeAnalysisContext context)
    {
        // Case 1: Direct member access — e.g., result.Messages, result.Code
        if (expression is MemberAccessExpressionSyntax directAccess)
        {
            return IsMemberAccessOnResult(directAccess, context);
        }

        // Case 3 (FDW-8868): the failure reason read off another result, result.FailureReason(), which Failure.From takes as its message
        if (expression is InvocationExpressionSyntax { ArgumentList.Arguments.Count: 0, Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "FailureReason" } reasonAccess } &&
            context.SemanticModel.GetTypeInfo(reasonAccess.Expression, context.CancellationToken).Type is { } reasonType)
        {
            return ResultCodeSymbols.For(context.SemanticModel.Compilation).IsUnion(reasonType);
        }

        // Case 2: Method call on a member — e.g., result.Messages.ToArray(), result.Messages.ToList()
        if (expression is InvocationExpressionSyntax chainedInvocation &&
            chainedInvocation.Expression is MemberAccessExpressionSyntax outerAccess)
        {
            // The receiver of the method call (e.g., result.Messages for .ToArray())
            var receiver = outerAccess.Expression;

            if (receiver is MemberAccessExpressionSyntax innerAccess)
            {
                return IsMemberAccessOnResult(innerAccess, context);
            }
        }

        return false;
    }

    /// <summary>
    /// Checks whether a member access expression accesses one of the tracked properties
    /// on a result.
    /// </summary>
    private static bool IsMemberAccessOnResult(MemberAccessExpressionSyntax memberAccess, SyntaxNodeAnalysisContext context)
    {
        var memberName = memberAccess.Name.Identifier.Text;

        // Only flag the known result properties
        if (!ResultPropertyNames.Contains(memberName))
            return false;

        // Get the type of the object being accessed (e.g., the type of 'result' in 'result.Messages')
        var receiverTypeInfo = context.SemanticModel.GetTypeInfo(memberAccess.Expression, context.CancellationToken);
        var receiverType = receiverTypeInfo.Type;

        if (receiverType is null)
            return false;

        return ResultCodeSymbols.For(context.SemanticModel.Compilation).IsUnion(receiverType);
    }

    private static bool IsTestProject(SyntaxNodeAnalysisContext context)
    {
        var assemblyName = context.SemanticModel.Compilation.AssemblyName;
        if (assemblyName == null)
            return false;

        return assemblyName.EndsWith(".Tests", System.StringComparison.OrdinalIgnoreCase) ||
               assemblyName.EndsWith(".Test", System.StringComparison.OrdinalIgnoreCase) ||
               assemblyName.IndexOf(".Tests.", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
               assemblyName.IndexOf(".Test.", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }
}

using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.Analyzers;

/// <summary>
/// Analyzer that detects catch blocks in methods returning a result where the caught
/// exception's information is not propagated in the returned result.
/// Fdw convention: Catch blocks in methods returning a result must propagate
/// exception information through the result, either as a Failure with message or a Success
/// with message for retry scenarios.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class ExceptionNotPropagatedAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Diagnostic ID for exception not propagated violation.
    /// </summary>
    public const string DiagnosticId = "FDW014";

    private const string Title = "Exception not propagated in the result";
    private const string MessageFormat = "Exception caught in '{0}' but not propagated in the returned result";
    private const string Description = "Fdw convention: Catch blocks in methods returning a result must propagate exception information through the result, either as a Failure with message or a Success with message for retry scenarios.";
    private const string Category = "Usage";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description);

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterSyntaxNodeAction(AnalyzeCatchClause, SyntaxKind.CatchClause);
    }

    private static void AnalyzeCatchClause(SyntaxNodeAnalysisContext context)
    {
        // Skip test projects
        if (IsTestProject(context))
            return;

        var catchClause = (CatchClauseSyntax)context.Node;

        // Find the enclosing method or local function
        var enclosingMethod = FindEnclosingMethod(catchClause);
        if (enclosingMethod == null)
            return;

        string methodName;
        ITypeSymbol? returnType;

        if (enclosingMethod is MethodDeclarationSyntax methodDecl)
        {
            var methodSymbol = context.SemanticModel.GetDeclaredSymbol(methodDecl, context.CancellationToken);
            if (methodSymbol == null)
                return;

            methodName = methodSymbol.Name;
            returnType = methodSymbol.ReturnType;
        }
        else if (enclosingMethod is LocalFunctionStatementSyntax localFunc)
        {
            var localSymbol = context.SemanticModel.GetDeclaredSymbol(localFunc, context.CancellationToken);
            if (localSymbol == null)
                return;

            methodName = localSymbol.Name;
            returnType = localSymbol.ReturnType;
        }
        else
        {
            return;
        }

        // Only a member that returns a result, or a Task or ValueTask of one
        if (!ResultCodeSymbols.For(context.SemanticModel.Compilation).IsUnion(returnType))
            return;

        // Check if the catch block has a throw statement (re-throwing is fine)
        if (HasThrowStatement(catchClause))
            return;

        // Check if the catch block has return statements
        var returnStatements = catchClause.Block.DescendantNodes()
            .OfType<ReturnStatementSyntax>()
            .ToList();

        // No return statement at all in a result-returning method catch block
        if (returnStatements.Count == 0)
        {
            // Skip empty catch blocks with no exception variable — intentional "swallow and continue"
            // e.g., catch { /* timezone fallback */ } — bare catch with no statements
            if (catchClause.Declaration == null && catchClause.Block.Statements.Count == 0)
                return;

            var diagnostic = Diagnostic.Create(
                Rule,
                catchClause.CatchKeyword.GetLocation(),
                methodName);

            context.ReportDiagnostic(diagnostic);
            return;
        }

        // Inspect each return statement
        foreach (var returnStatement in returnStatements)
        {
            // Skip return statements that are inside nested lambdas, anonymous methods, or local functions
            if (IsInsideNestedFunction(returnStatement, catchClause))
                continue;

            if (!IsReturnPropagatingException(returnStatement, context))
            {
                var diagnostic = Diagnostic.Create(
                    Rule,
                    returnStatement.GetLocation(),
                    methodName);

                context.ReportDiagnostic(diagnostic);
            }
        }
    }

    private static SyntaxNode? FindEnclosingMethod(SyntaxNode node)
    {
        var current = node.Parent;
        while (current != null)
        {
            if (current is MethodDeclarationSyntax || current is LocalFunctionStatementSyntax)
                return current;

            current = current.Parent;
        }

        return null;
    }

    private static bool HasThrowStatement(CatchClauseSyntax catchClause)
    {
        foreach (var node in catchClause.Block.DescendantNodes())
        {
            if (node is ThrowStatementSyntax)
                return true;

            // Also check throw expressions (C# 7+)
            if (node is ThrowExpressionSyntax)
                return true;
        }

        return false;
    }

    private static bool IsInsideNestedFunction(ReturnStatementSyntax returnStatement, CatchClauseSyntax catchClause)
    {
        var current = returnStatement.Parent;
        while (current != null && current != catchClause)
        {
            if (current is LambdaExpressionSyntax ||
                current is AnonymousMethodExpressionSyntax ||
                current is LocalFunctionStatementSyntax)
            {
                return true;
            }

            current = current.Parent;
        }

        return false;
    }

    private static bool IsReturnPropagatingException(
        ReturnStatementSyntax returnStatement,
        SyntaxNodeAnalysisContext context)
    {
        var expression = returnStatement.Expression;
        if (expression == null)
            return false;

        // Handle await expressions: unwrap to get the inner invocation
        if (expression is AwaitExpressionSyntax awaitExpr)
            expression = awaitExpr.Expression;

        // Why a union built from one case is read by that case (FDW-8868): `new Result<T>(Failure.From(...))` is the form where no union
        // conversion applies, and what it carries is what its argument carries.
        if (expression is BaseObjectCreationExpressionSyntax { ArgumentList.Arguments: [{ Expression: InvocationExpressionSyntax wrapped }] } created &&
            ResultCodeSymbols.For(context.SemanticModel.Compilation).IsUnion(context.SemanticModel.GetTypeInfo(created, context.CancellationToken).Type))
        {
            expression = wrapped;
        }

        // Check if the returned expression is an invocation
        if (expression is InvocationExpressionSyntax invocation)
        {
            // Handle Task.FromResult(...) wrapping
            if (IsTaskFromResultCall(invocation, context) &&
                invocation.ArgumentList.Arguments.Count == 1)
            {
                var innerExpression = invocation.ArgumentList.Arguments[0].Expression;
                if (innerExpression is InvocationExpressionSyntax innerInvocation)
                    return IsAcceptableResultInvocation(innerInvocation, context);

                return false;
            }

            // Check if it's a direct result factory call
            if (IsAcceptableResultInvocation(invocation, context))
                return true;

            // Accept helper methods that return a result
            // (delegating result creation to a helper method like HandleCancellation/HandleException)
            var symbolInfo = context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken);
            if (symbolInfo.Symbol is IMethodSymbol calledMethod)
            {
                var symbols = ResultCodeSymbols.For(context.SemanticModel.Compilation);

                // Why a union's own factories are left out here (FDW-8868): IsAcceptableResultInvocation judged them.
                if (!(calledMethod.IsStatic && symbols.IsUnion(calledMethod.ContainingType)) && symbols.IsUnion(calledMethod.ReturnType))
                    return true;
            }
        }

        return false;
    }

    private static bool IsAcceptableResultInvocation(
        InvocationExpressionSyntax invocation,
        SyntaxNodeAnalysisContext context)
    {
        // Get the method symbol
        var symbolInfo = context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken);
        if (symbolInfo.Symbol is not IMethodSymbol methodSymbol)
            return false;

        // How the factories are judged (FDW-8868): Failure.From is a failure and carries what it is given; a cancel
        // is the caller's; Succeeded and NoValue carry the exception only in a message given after the value, if any.
        var symbols = ResultCodeSymbols.For(context.SemanticModel.Compilation);
        if (symbols.IsUnionFailureFactory(methodSymbol))
            return invocation.ArgumentList.Arguments.Count >= 1;

        if (symbols.IsUnionCancelFactory(methodSymbol))
            return true;

        if (symbols.IsUnionSuccessFactory(methodSymbol))
        {
            return invocation.ArgumentList.Arguments.Count >=
                   (methodSymbol.ContainingType is { Arity: 1 } && string.Equals(methodSymbol.Name, "Succeeded", System.StringComparison.Ordinal) ? 2 : 1);
        }

        return false;
    }

    private static bool IsTaskFromResultCall(
        InvocationExpressionSyntax invocation,
        SyntaxNodeAnalysisContext context)
    {
        var symbolInfo = context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken);
        if (symbolInfo.Symbol is not IMethodSymbol methodSymbol)
            return false;

        return string.Equals(methodSymbol.Name, "FromResult", System.StringComparison.Ordinal) &&
               string.Equals(methodSymbol.ContainingType?.Name, "Task", System.StringComparison.Ordinal) &&
               string.Equals(
                   methodSymbol.ContainingType?.ContainingNamespace?.ToDisplayString(),
                   "System.Threading.Tasks",
                   System.StringComparison.Ordinal);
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

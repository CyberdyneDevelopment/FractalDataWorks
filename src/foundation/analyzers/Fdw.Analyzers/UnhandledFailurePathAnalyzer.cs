using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.Analyzers;

/// <summary>
/// Analyzer that warns when a result is checked for success but the failure path is silently ignored.
/// Fdw convention: When checking a result for success, the failure path must also be explicitly handled.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UnhandledFailurePathAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Diagnostic ID for unhandled failure path violation.
    /// </summary>
    public const string DiagnosticId = "FDW013";

    private const string Title = "Result failure path is not handled";
    private const string MessageFormat = "The failure path for '{0}' is not handled — add an else clause, guard return, or subsequent failure check";
    private const string Description = "Fdw convention: When checking a result for success, the failure path must also be explicitly handled.";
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

        context.RegisterSyntaxNodeAction(AnalyzeIfStatement, SyntaxKind.IfStatement);
    }

    private static void AnalyzeIfStatement(SyntaxNodeAnalysisContext context)
    {
        // Skip test projects
        if (IsTestProject(context))
            return;

        var ifStatement = (IfStatementSyntax)context.Node;

        // Extract the variable name and determine the branch kind from the condition
        var analysisResult = AnalyzeCondition(ifStatement.Condition, context.SemanticModel);
        if (analysisResult == null)
            return;

        var variableName = analysisResult.Value.VariableName;
        var isSuccessBranch = analysisResult.Value.IsSuccessBranch;

        // For failure-branch patterns (guard patterns), skip entirely — these ARE proper failure handling
        // e.g., if (result.IsFailure) return ...; or if (!result.IsSuccess) return ...;
        if (!isSuccessBranch)
            return;

        // Keep-first: the branch only assigns the result it checks (FDW-8872)
        if (OnlyKeepsTheFirst(ifStatement.Statement, variableName))
            return;

        // For success-branch patterns: if (result.IsSuccess)
        // Check 1: If the if has an else clause, the failure path is handled
        if (ifStatement.Else != null)
            return;

        // Check 2: If the if body always returns or throws, code after is the failure path (guard-like)
        if (BlockAlwaysExits(ifStatement.Statement))
            return;

        // Check 3: Check if a subsequent statement in the SAME block checks the same variable for failure
        if (HasSubsequentFailureCheck(ifStatement, variableName, context.SemanticModel))
            return;

        // Check 4: Check if the same variable is passed up after the if (passthrough pattern)
        // e.g., if (result.IsSuccess) { /* extra work */ } return result; — failure IS returned as-is. Passing it up through
        // PassUp, WithoutValue, Caused, Chain or WithDetails, or handing it to ResultTypes, passes the failure up as well (FDW-5476).
        if (HasSubsequentPassUp(ifStatement, variableName, context))
            return;

        // Check 5: Only enforce in methods that return a result (best-effort checks in void methods are OK)
        if (!EnclosingMethodReturnsResult(ifStatement, context.SemanticModel))
            return;

        // None of the above — report FDW013
        var diagnostic = Diagnostic.Create(
            Rule,
            ifStatement.IfKeyword.GetLocation(),
            variableName);

        context.ReportDiagnostic(diagnostic);
    }

    /// <summary>
    /// The result <paramref name="ifStatement"/> checks, when it is a success branch this rule accepts only because a later check handles the
    /// other path, and every later check is one a cancel passes (FDW-6062, reported by FDW070); <see langword="null"/> otherwise.
    /// </summary>
    /// <remarks>
    /// Why a later failure check is not enough with three states: a cancel is not a failure (FDW-6067), so <c>if (r.IsFailure)</c> is false
    /// for a cancel, so a cancel that was not a success passes both checks and nothing deals with it. The other path is dealt with for a cancel
    /// by a later check that is true for a cancel and never for a success (<c>!r.IsSuccess</c>, <c>r.IsCancelled</c>), or by the paths this
    /// rule already accepts that a cancel cannot slip through: an else, a branch that always exits, a pass-up after it.
    /// </remarks>
    internal static string? CancelPassesOtherPath(IfStatementSyntax ifStatement, SyntaxNodeAnalysisContext context)
    {
        if (AnalyzeCondition(ifStatement.Condition, context.SemanticModel) is not { } analysis ||
            !analysis.IsSuccessBranch ||
            ifStatement.Else != null ||
            BlockAlwaysExits(ifStatement.Statement) ||
            !HasSubsequentFailureCheck(ifStatement, analysis.VariableName, context.SemanticModel) ||
            HasSubsequentPassUp(ifStatement, analysis.VariableName, context) ||
            !EnclosingMethodReturnsResult(ifStatement, context.SemanticModel) ||
            HasSubsequentCancelCheck(ifStatement, analysis.VariableName))
        {
            return null;
        }

        return analysis.VariableName;
    }

    // Why "true for a cancel and never for a success": such a check is the code that runs for a cancel; a check that is true for a success
    // as well is not the other path.
    private static bool HasSubsequentCancelCheck(IfStatementSyntax ifStatement, string variableName)
    {
        if (ifStatement.Parent is not BlockSyntax parentBlock)
            return false;

        foreach (var statement in parentBlock.Statements)
        {
            if (statement.SpanStart <= ifStatement.SpanStart || statement is not IfStatementSyntax subsequentIf)
                continue;

            var states = ResultStateGuards.When(subsequentIf.Condition, variableName, true);
            if (ResultStateGuards.AdmitsCancel(states) && (states & ResultStateGuards.Success) == 0)
                return true;
        }

        return false;
    }

    private static ConditionAnalysisResult? AnalyzeCondition(ExpressionSyntax condition, SemanticModel semanticModel)
    {
        // Unwrap parenthesized expressions
        condition = UnwrapParentheses(condition);

        // Handle negation: !result.IsFailure → success branch, !result.IsSuccess → failure branch
        if (condition is PrefixUnaryExpressionSyntax prefixUnary &&
            prefixUnary.IsKind(SyntaxKind.LogicalNotExpression))
        {
            var inner = UnwrapParentheses(prefixUnary.Operand);
            var innerResult = ExtractMemberAccess(inner, semanticModel);
            if (innerResult != null)
            {
                // !IsFailure → success branch; !IsSuccess → failure branch
                var isSuccessBranch = string.Equals(innerResult.Value.PropertyName, "IsFailure", System.StringComparison.Ordinal);
                return new ConditionAnalysisResult(innerResult.Value.VariableName, isSuccessBranch);
            }

            return null;
        }

        // Handle direct member access: result.IsSuccess or result.IsFailure
        var directResult = ExtractMemberAccess(condition, semanticModel);
        if (directResult != null)
        {
            // IsSuccess → success branch; IsFailure → failure branch
            var isSuccessBranch = string.Equals(directResult.Value.PropertyName, "IsSuccess", System.StringComparison.Ordinal);
            return new ConditionAnalysisResult(directResult.Value.VariableName, isSuccessBranch);
        }

        // Handle compound conditions: result.IsSuccess && something
        if (condition is BinaryExpressionSyntax binaryExpression &&
            binaryExpression.IsKind(SyntaxKind.LogicalAndExpression))
        {
            // Check left side first, then right side
            var leftResult = AnalyzeCondition(binaryExpression.Left, semanticModel);
            if (leftResult != null)
                return leftResult;

            var rightResult = AnalyzeCondition(binaryExpression.Right, semanticModel);
            if (rightResult != null)
                return rightResult;
        }

        return null;
    }

    private static MemberAccessResult? ExtractMemberAccess(ExpressionSyntax expression, SemanticModel semanticModel)
    {
        // Why HasSucceeded reads as IsSuccess (FDW-8868): it is the unions' success branch, true where the value can be used, so what it guards
        // is the success path and what it leaves is the other one.
        if (expression is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "HasSucceeded" } succeeded })
        {
            return GetVariableName(succeeded.Expression) is { } succeededName && IsResultType(semanticModel.GetTypeInfo(succeeded.Expression).Type)
                ? new MemberAccessResult(succeededName, "IsSuccess")
                : null;
        }

        if (expression is not MemberAccessExpressionSyntax memberAccess)
            return null;

        var propertyName = memberAccess.Name.Identifier.Text;

        // Only interested in IsSuccess or IsFailure
        if (!string.Equals(propertyName, "IsSuccess", System.StringComparison.Ordinal) &&
            !string.Equals(propertyName, "IsFailure", System.StringComparison.Ordinal))
        {
            return null;
        }

        // Get the variable name from the left side of the member access
        var variableName = GetVariableName(memberAccess.Expression);
        if (variableName == null)
            return null;

        // Verify the type is a result via semantic model
        var typeInfo = semanticModel.GetTypeInfo(memberAccess.Expression);
        if (!IsResultType(typeInfo.Type))
            return null;

        return new MemberAccessResult(variableName, propertyName);
    }

    // Why a branch that only assigns the checked result is not a dropped path (FDW-8872, r756: 14 sites): `if (first.IsSuccess) first = next;`
    // keeps the first failure of a loop or an undo run. The other path is the one where a failure is already held, and nothing on it is lost.
    private static bool OnlyKeepsTheFirst(StatementSyntax body, string variableName) =>
        (body is BlockSyntax { Statements: [var only] } ? only : body) is ExpressionStatementSyntax { Expression: AssignmentExpressionSyntax assignment } &&
        assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) &&
        string.Equals(GetVariableName(assignment.Left), variableName, System.StringComparison.Ordinal);

    private static string? GetVariableName(ExpressionSyntax expression)
    {
        // Simple identifier: result
        if (expression is IdentifierNameSyntax identifier)
            return identifier.Identifier.Text;

        // Member access: this.result or obj.Result
        if (expression is MemberAccessExpressionSyntax memberAccess)
            return memberAccess.ToString();

        return null;
    }

    // The unions Result and Result<T> only: the cases Failure, Cancelled and Unsuccessful hold no success to check for.
    private static bool IsResultType(ITypeSymbol? type) =>
        type is { Name: "Result" } && string.Equals(type.ContainingNamespace?.ToDisplayString(), "Fdw.Results", System.StringComparison.Ordinal);

    private static bool BlockAlwaysExits(StatementSyntax statement)
    {
        // A block statement: check if all code paths exit
        if (statement is BlockSyntax block)
        {
            if (block.Statements.Count == 0)
                return false;

            return StatementAlwaysExits(block.Statements.Last());
        }

        // A single statement (no braces)
        return StatementAlwaysExits(statement);
    }

    private static bool StatementAlwaysExits(StatementSyntax statement)
    {
        switch (statement)
        {
            case ReturnStatementSyntax:
            case ThrowStatementSyntax:
            case BreakStatementSyntax:
            case ContinueStatementSyntax:
                return true;

            case BlockSyntax block:
                return block.Statements.Count > 0 && StatementAlwaysExits(block.Statements.Last());

            case IfStatementSyntax ifStatement:
                // Both branches must always exit
                if (ifStatement.Else == null)
                    return false;

                return BlockAlwaysExits(ifStatement.Statement) &&
                       BlockAlwaysExits(ifStatement.Else.Statement);

            case SwitchStatementSyntax switchStatement:
                // All sections must exit, and there must be a default
                var hasDefault = switchStatement.Sections.Any(s =>
                    s.Labels.Any(l => l is DefaultSwitchLabelSyntax));

                if (!hasDefault)
                    return false;

                return switchStatement.Sections.All(s =>
                    s.Statements.Count > 0 && StatementAlwaysExits(s.Statements.Last()));

            default:
                return false;
        }
    }

    private static bool HasSubsequentFailureCheck(IfStatementSyntax ifStatement, string variableName, SemanticModel semanticModel)
    {
        // The if statement must be inside a block to have subsequent statements
        if (ifStatement.Parent is not BlockSyntax parentBlock)
            return false;

        var statements = parentBlock.Statements;
        var ifIndex = -1;

        for (var i = 0; i < statements.Count; i++)
        {
            if (statements[i] == ifStatement)
            {
                ifIndex = i;
                break;
            }
        }

        if (ifIndex < 0)
            return false;

        // Check subsequent statements for a failure check on the same variable
        for (var i = ifIndex + 1; i < statements.Count; i++)
        {
            if (statements[i] is IfStatementSyntax subsequentIf)
            {
                if (IsFailureCheckForVariable(subsequentIf.Condition, variableName, semanticModel))
                    return true;
            }
        }

        return false;
    }

    private static bool IsFailureCheckForVariable(ExpressionSyntax condition, string variableName, SemanticModel semanticModel)
    {
        condition = UnwrapParentheses(condition);

        // Check for: variableName.IsFailure
        if (condition is MemberAccessExpressionSyntax memberAccess)
        {
            var propName = memberAccess.Name.Identifier.Text;
            if (string.Equals(propName, "IsFailure", System.StringComparison.Ordinal))
            {
                var leftName = GetVariableName(memberAccess.Expression);
                if (string.Equals(leftName, variableName, System.StringComparison.Ordinal))
                {
                    // Verify it's still a result type
                    var typeInfo = semanticModel.GetTypeInfo(memberAccess.Expression);
                    return IsResultType(typeInfo.Type);
                }
            }
        }

        // Check for: !variableName.IsSuccess
        if (condition is PrefixUnaryExpressionSyntax prefixUnary &&
            prefixUnary.IsKind(SyntaxKind.LogicalNotExpression))
        {
            var inner = UnwrapParentheses(prefixUnary.Operand);
            if (inner is MemberAccessExpressionSyntax innerMemberAccess)
            {
                var propName = innerMemberAccess.Name.Identifier.Text;
                if (string.Equals(propName, "IsSuccess", System.StringComparison.Ordinal))
                {
                    var leftName = GetVariableName(innerMemberAccess.Expression);
                    if (string.Equals(leftName, variableName, System.StringComparison.Ordinal))
                    {
                        var typeInfo = semanticModel.GetTypeInfo(innerMemberAccess.Expression);
                        return IsResultType(typeInfo.Type);
                    }
                }
            }
        }

        return false;
    }

    private static bool HasSubsequentPassUp(IfStatementSyntax ifStatement, string variableName, SyntaxNodeAnalysisContext context)
    {
        if (ifStatement.Parent is not BlockSyntax parentBlock)
            return false;

        var statements = parentBlock.Statements;
        var ifIndex = -1;

        for (var i = 0; i < statements.Count; i++)
        {
            if (statements[i] == ifStatement)
            {
                ifIndex = i;
                break;
            }
        }

        if (ifIndex < 0)
            return false;

        var symbols = ResultCodeSymbols.For(context.SemanticModel.Compilation);
        for (var i = ifIndex + 1; i < statements.Count; i++)
        {
            if (statements[i] is ReturnStatementSyntax returnStatement &&
                ResultDealing.Deals(returnStatement, variableName, context.SemanticModel, symbols, context.CancellationToken))
            {
                return true;
            }
        }

        return false;
    }

    private static bool EnclosingMethodReturnsResult(IfStatementSyntax ifStatement, SemanticModel semanticModel)
    {
        var current = ifStatement.Parent;
        while (current != null)
        {
            if (current is MethodDeclarationSyntax methodDecl)
            {
                var methodSymbol = semanticModel.GetDeclaredSymbol(methodDecl);
                if (methodSymbol == null)
                    return true; // Cannot determine; assume yes to avoid false negatives

                return IsResultReturnType(methodSymbol.ReturnType);
            }

            if (current is LocalFunctionStatementSyntax localFunc)
            {
                var localSymbol = semanticModel.GetDeclaredSymbol(localFunc);
                if (localSymbol == null)
                    return true;

                return IsResultReturnType(localSymbol.ReturnType);
            }

            current = current.Parent;
        }

        return true; // Cannot find enclosing method; assume yes
    }

    private static bool IsResultReturnType(ITypeSymbol? type)
    {
        if (type == null)
            return false;

        // Unwrap Task<T> or ValueTask<T>
        if (type is INamedTypeSymbol namedType && namedType.IsGenericType)
        {
            var typeName = namedType.Name;
            var namespaceName = namedType.ContainingNamespace?.ToDisplayString();

            if ((string.Equals(typeName, "Task", System.StringComparison.Ordinal) ||
                 string.Equals(typeName, "ValueTask", System.StringComparison.Ordinal)) &&
                string.Equals(namespaceName, "System.Threading.Tasks", System.StringComparison.Ordinal) &&
                namedType.TypeArguments.Length == 1)
            {
                type = namedType.TypeArguments[0];
            }
        }

        return IsResultType(type);
    }

    private static ExpressionSyntax UnwrapParentheses(ExpressionSyntax expression)
    {
        while (expression is ParenthesizedExpressionSyntax parenthesized)
        {
            expression = parenthesized.Expression;
        }

        return expression;
    }

    private static bool IsTestProject(SyntaxNodeAnalysisContext context)
    {
        var assemblyName = context.SemanticModel.Compilation.AssemblyName;
        if (assemblyName == null)
            return false;

        return assemblyName.EndsWith(".Tests", System.StringComparison.OrdinalIgnoreCase) ||
               assemblyName.IndexOf(".Test.", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private readonly struct ConditionAnalysisResult
    {
        public ConditionAnalysisResult(string variableName, bool isSuccessBranch)
        {
            VariableName = variableName;
            IsSuccessBranch = isSuccessBranch;
        }

        public string VariableName { get; }
        public bool IsSuccessBranch { get; }
    }

    private readonly struct MemberAccessResult
    {
        public MemberAccessResult(string variableName, string propertyName)
        {
            VariableName = variableName;
            PropertyName = propertyName;
        }

        public string VariableName { get; }
        public string PropertyName { get; }
    }
}

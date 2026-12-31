using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.Analyzers;

/// <summary>
/// FDW083 (FDW-8839): a failure made from a result code writes no log line unless the overload takes a logger.
/// <c>Failure.From(code, logger, details)</c> and <c>Chain(code, logger, details)</c> log; the overloads without a
/// logger do not, and a failure that was never logged is a failure nobody can find in the log. On 2.0 the same holds for the result
/// unions: <c>Failure.From(code, logger, details)</c> and <c>inner.Chain(code, logger, details)</c> log, and the overloads without a
/// logger do not (FDW-8934).
/// </summary>
/// <remarks>
/// <para>
/// Why a check of the call and not a sweep of sites: FDW003, FDW004, FDW013 and FDW015 look at direct
/// logger calls, hand-made messages and unhandled paths; none of them looks at whether a code-based failure is logged, so 183 sites
/// made one with no logger and no analyzer said so.
/// </para>
/// <para>
/// What is judged: a call, resolved by the semantic model, of <c>Failure.From</c>, or of the instance <c>Chain</c> of <c>Result</c>, <c>Result&lt;T&gt;</c>,
/// <c>Failure</c> or <c>Unsuccessful</c> (all in <c>Fdw.Results</c>), whose first parameter is an <c>IResultCode</c> and which has no logger parameter. A failure made from a
/// MessageLogging message (<c>Failure.From(SomeLog.X(logger, ...))</c>) is not a code-based failure and is
/// not looked at.
/// </para>
/// <para>
/// What is allowed: the same member passes the failure's message to a MessageLogging method, that is, calls a method marked
/// <c>[MessageLogging]</c> with an argument that names the variable the failure is assigned to, or, for <c>Chain</c>, the inner
/// result. A MessageLogging call about something else in the member does not count: the rule says "logs nothing else for that failure".
/// </para>
/// <para>
/// How it turns on: only where the build property <c>FDW_RequireFailureLogger</c> is <c>true</c>, so a project states it when its
/// sweep is merged and cannot slip back, and the whole tree states it once when every project passes. The property is made visible
/// to the analyzer by a <c>CompilerVisibleProperty</c> item in <c>Directory.Build.props</c>.
/// </para>
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CodeFailureWithoutLoggerAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic id of a code-based failure made with no logger.</summary>
    public const string DiagnosticId = "FDW083";

    /// <summary>The build property that turns the check on for a project.</summary>
    public const string PropertyName = "FDW_RequireFailureLogger";

    private const string Title = "A failure made from a result code must be logged";
    private const string MessageFormat = "'{0}' is called with a result code and no logger, so it writes no log line: call '{1}', or pass this failure's message to a MessageLogging method";
    private const string Description = "Fdw convention: a failure made from a result code is logged by the overload that takes the logger. The overloads without one write nothing, so the failure cannot be found in the log. A method that already passes the same failure's message to a MessageLogging method is allowed.";
    private const string Category = "Usage";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: Description);

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();

        context.RegisterCompilationStartAction(start =>
        {
            if (!IsRequired(start.Options.AnalyzerConfigOptionsProvider))
                return;

            start.RegisterSyntaxNodeAction(AnalyzeInvocation, SyntaxKind.InvocationExpression);
        });
    }

    private static bool IsRequired(AnalyzerConfigOptionsProvider options) =>
        options.GlobalOptions.TryGetValue("build_property." + PropertyName, out var stated)
        && bool.TryParse(stated, out var required)
        && required;

    private static void AnalyzeInvocation(SyntaxNodeAnalysisContext context)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        if (context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol method)
            return;

        if (!IsCodeBasedWithoutLogger(method))
            return;

        var chains = string.Equals(method.Name, "Chain", System.StringComparison.Ordinal);
        if (IsLoggedByTheMember(invocation, chains ? InnerOf(invocation) : null, context))
            return;

        context.ReportDiagnostic(Diagnostic.Create(
            Rule,
            invocation.GetLocation(),
            method.Name,
            chains ? "Chain(code, logger, details)" : "Failure.From(code, logger, details)"));
    }

    // Failure.From, or the Chain of a result, whose first parameter is the result code and which takes no logger.
    private static bool IsCodeBasedWithoutLogger(IMethodSymbol method) =>
        (IsUnionFailure(method) || IsUnionChain(method))
        && method.Parameters.Length > 0
        && string.Equals(method.Parameters[0].Type.Name, "IResultCode", System.StringComparison.Ordinal)
        && !method.Parameters.Any(parameter => string.Equals(parameter.Type.Name, "ILogger", System.StringComparison.Ordinal));

    private static bool IsUnionFailure(IMethodSymbol method) =>
        method.ContainingType is { Name: "Failure" } type
        && InResults(type)
        && string.Equals(method.Name, "From", System.StringComparison.Ordinal);

    // The instance Chain of a result that may hold a failure: Result, Result<T>, Failure and Unsuccessful. A Cancelled's Chain is a cancel's.
    private static bool IsUnionChain(IMethodSymbol method) =>
        !method.IsStatic
        && method.ContainingType is { Name: "Result" or "Failure" or "Unsuccessful" } type
        && InResults(type)
        && string.Equals(method.Name, "Chain", System.StringComparison.Ordinal);

    private static bool InResults(INamedTypeSymbol type) =>
        string.Equals(type.ContainingNamespace?.ToDisplayString(), "Fdw.Results", System.StringComparison.Ordinal);

    // The result a Chain puts its code in front of: its receiver.
    private static ExpressionSyntax? InnerOf(InvocationExpressionSyntax chain) => (chain.Expression as MemberAccessExpressionSyntax)?.Expression;

    // The member passes the failure's message to a MessageLogging method: a call of a [MessageLogging] method with an argument that
    // names the variable the failure is assigned to or, for a Chain, the inner result.
    private static bool IsLoggedByTheMember(InvocationExpressionSyntax failure, ExpressionSyntax? inner, SyntaxNodeAnalysisContext context)
    {
        if (inner is not null && IsAMessageFailure(inner, context))
            return true;

        var names = NamesOfTheFailure(failure, inner);
        if (names.Count == 0)
            return false;

        var member = failure.Ancestors().FirstOrDefault(node =>
            node is BaseMethodDeclarationSyntax or AccessorDeclarationSyntax or PropertyDeclarationSyntax or IndexerDeclarationSyntax);
        if (member is null)
            return false;

        return member.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(call =>
            !ReferenceEquals(call, failure)
            && IsMessageLoggingCall(call, context)
            && call.ArgumentList.Arguments.Any(argument =>
                argument.Expression.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().Any(name => names.Contains(name.Identifier.Text))));
    }

    // A Chain whose inner result is made in place from a message (Failure.From(message)) puts a code on a failure whose line was written
    // when the message was made: a message is made by a MessageLogging method, which writes it once, and a failure made from one is not looked
    // at (FDW-9187). The Chain adds the code and no second line, the shape of CredentialRefusals (one line per refused sign-in).
    private static bool IsAMessageFailure(ExpressionSyntax inner, SyntaxNodeAnalysisContext context) =>
        inner is InvocationExpressionSyntax call
        && context.SemanticModel.GetSymbolInfo(call, context.CancellationToken).Symbol is IMethodSymbol method
        && IsUnionFailure(method)
        && method.Parameters.Length > 0
        && method.Parameters[0].Type.ToDisplayString().Contains("IGenericMessage");

    private static HashSet<string> NamesOfTheFailure(InvocationExpressionSyntax failure, ExpressionSyntax? inner)
    {
        var names = new HashSet<string>(System.StringComparer.Ordinal);

        if (failure.Parent is EqualsValueClauseSyntax { Parent: VariableDeclaratorSyntax declarator })
            names.Add(declarator.Identifier.Text);
        else if (failure.Parent is AssignmentExpressionSyntax { Left: IdentifierNameSyntax assigned })
            names.Add(assigned.Identifier.Text);

        if (inner is not null)
        {
            foreach (var name in inner.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
                names.Add(name.Identifier.Text);
        }

        return names;
    }

    private static bool IsMessageLoggingCall(InvocationExpressionSyntax call, SyntaxNodeAnalysisContext context) =>
        context.SemanticModel.GetSymbolInfo(call, context.CancellationToken).Symbol is IMethodSymbol method
        && method.GetAttributes().Any(attribute =>
            attribute.AttributeClass is { Name: "MessageLoggingAttribute" } type
            && string.Equals(type.ContainingNamespace?.ToDisplayString(), "Fdw.MessageLogging", System.StringComparison.Ordinal));
}

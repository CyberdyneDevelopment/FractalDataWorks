using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Fdw.Analyzers;

/// <summary>
/// Analyzer that warns against direct ILogger calls outside of MessageLogging static classes.
/// Fdw convention: All logging should go through [MessageLogging] attributed methods.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DirectLoggerCallAnalyzer : DiagnosticAnalyzer
{
    /// <summary>
    /// Diagnostic ID for direct logger call violation.
    /// </summary>
    public const string DiagnosticId = "FDW003";

    private const string Title = "Use MessageLogging method instead of direct ILogger call";
    private const string MessageFormat = "Direct '{0}' call should be replaced with a MessageLogging method from a *Log static class";
    private const string Description = "Fdw convention: Use MessageLogging methods (e.g., DomainLog.OperationFailed) instead of direct ILogger calls. This ensures structured logging integration with the Result framework.";
    private const string Category = "Usage";

    private static readonly DiagnosticDescriptor Rule = new(
        DiagnosticId,
        Title,
        MessageFormat,
        Category,
        DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: Description);

    // Logger methods that should be flagged
    private static readonly ImmutableHashSet<string> LoggerMethods = ImmutableHashSet.Create(
        "Log",
        "LogTrace",
        "LogDebug",
        "LogInformation",
        "LogWarning",
        "LogError",
        "LogCritical");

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
        var invocation = (InvocationExpressionSyntax)context.Node;
        if (CalledName(invocation.Expression) is not { } name || !LoggerMethods.Contains(name) || IsInALogClass(invocation))
            return;

        if (context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol called ||
            !IsLoggerType(CalledOn(called)) || WritesALineOfItsKind(called, context))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rule, invocation.GetLocation(), name));
    }

    // logger.LogError(...) and LoggerExtensions.LogError(logger, ...) have the first shape, logger?.LogError(...) the second.
    private static string? CalledName(ExpressionSyntax called) => called switch
    {
        MemberAccessExpressionSyntax access => access.Name.Identifier.Text,
        MemberBindingExpressionSyntax binding => binding.Name.Identifier.Text,
        _ => null,
    };

    // A static class with a name on Log holds the MessageLogging methods.
    private static bool IsInALogClass(SyntaxNode node) =>
        node.Ancestors().OfType<ClassDeclarationSyntax>().FirstOrDefault() is { } containing &&
        containing.Identifier.Text.EndsWith("Log", System.StringComparison.Ordinal) &&
        containing.Modifiers.Any(SyntaxKind.StaticKeyword);

    // LogTrace to LogCritical are extension methods: the class that declares them is no logger, their first parameter is.
    private static INamedTypeSymbol? CalledOn(IMethodSymbol called) => called switch
    {
        { ReducedFrom: { } declared } => CalledOn(declared),
        { IsExtensionMethod: true } => called.Parameters[0].Type as INamedTypeSymbol,
        _ => called.ContainingType,
    };

    // Two methods write a line that no Log class can make: the Log of a logger, which passes on a line it was given, and the Log of a result code,
    // whose line has that code.
    private static bool WritesALineOfItsKind(IMethodSymbol called, SyntaxNodeAnalysisContext context) =>
        (IsLogOfALogger(called) && IsTheLogOf("ILogger", context)) || IsTheLogOf("IResultCode", context);

    private static bool IsTheLogOf(string contractName, SyntaxNodeAnalysisContext context) =>
        context.ContainingSymbol is IMethodSymbol { ContainingType: { } type } method &&
        type.AllInterfaces.Any(contract => string.Equals(contract.Name, contractName, System.StringComparison.Ordinal) && contract.GetMembers("Log")
            .Any(member => SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(member), method)));

    private static bool IsLogOfALogger(IMethodSymbol called) =>
        !called.IsExtensionMethod && string.Equals(called.Name, "Log", System.StringComparison.Ordinal);

    private static bool IsLoggerType(INamedTypeSymbol? type)
    {
        if (type == null)
            return false;

        // Check for ILogger or ILogger<T>
        var typeName = type.Name;
        if (string.Equals(typeName, "ILogger", System.StringComparison.Ordinal))
            return true;

        // Check interfaces
        foreach (var iface in type.AllInterfaces)
        {
            if (string.Equals(iface.Name, "ILogger", System.StringComparison.Ordinal))
                return true;
        }

        return false;
    }
}

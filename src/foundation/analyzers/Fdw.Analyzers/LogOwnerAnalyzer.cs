using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Fdw.Analyzers;

/// <summary>
/// FDW087 and FDW088 (FDW-9710): a Log class states who logs through it. The class is generic over its owner and each of its methods takes
/// <c>ILogger&lt;T&gt;</c> of that owner, so a call with another class's logger does not compile.
/// </summary>
/// <remarks>
/// FDW087 reports the logger parameter of a <c>[MessageLogging]</c> method whose type is not <c>ILogger&lt;T&gt;</c> of a type parameter of the Log class.
/// FDW088 reports a use of such a method with <c>object</c>, <c>dynamic</c> or an interface as the owner. Why: <c>ILogger&lt;out T&gt;</c> is covariant,
/// so an owner that is a base class takes the loggers of its derived classes, which is wanted, and the owner <c>object</c> takes every logger, which
/// skips the check.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class LogOwnerAnalyzer : DiagnosticAnalyzer
{
    /// <summary>Diagnostic ID for a log method whose logger is not the owner's.</summary>
    public const string PlainLoggerDiagnosticId = "FDW087";

    /// <summary>Diagnostic ID for an owner that is not a class of its own.</summary>
    public const string OwnerDiagnosticId = "FDW088";

    private static readonly DiagnosticDescriptor PlainLoggerRule = new(
        PlainLoggerDiagnosticId,
        "A log method does not take its owner's logger",
        "'{0}.{1}' takes '{2}': make the Log class generic over its owner and take ILogger<T> of that type parameter",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: false,
        description: "A Log class is generic over the class that logs through it, and each of its methods takes ILogger<T> of that type parameter. The compiler then refuses a call with another class's logger.");

    private static readonly DiagnosticDescriptor OwnerRule = new(
        OwnerDiagnosticId,
        "The owner of a Log class is object or an interface",
        "'{0}' is called with the owner '{1}', which takes the logger of other classes too: write the class whose logger is passed",
        "Usage",
        DiagnosticSeverity.Error,
        isEnabledByDefault: false,
        description: "ILogger<T> is covariant, so a Log class whose owner is object or an interface accepts the logger of any class, or of any class that implements the interface. The owner is the class that logs, or the base class whose code logs.");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [PlainLoggerRule, OwnerRule];

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterCompilationStartAction(start =>
        {
            if (start.Compilation.GetTypeByMetadataName("Fdw.MessageLogging.MessageLoggingAttribute") is not { } attribute)
                return;

            start.RegisterSymbolAction(symbol => AnalyzeDeclaration(symbol, attribute), SymbolKind.Method);
            start.RegisterOperationAction(
                operation => AnalyzeUse(operation, ((IInvocationOperation)operation.Operation).TargetMethod, attribute),
                OperationKind.Invocation);
            start.RegisterOperationAction(
                operation => AnalyzeUse(operation, ((IMethodReferenceOperation)operation.Operation).Method, attribute),
                OperationKind.MethodReference);
        });
    }

    private static void AnalyzeDeclaration(SymbolAnalysisContext context, INamedTypeSymbol attribute)
    {
        var method = (IMethodSymbol)context.Symbol;

        // The generated half of the method is the same method: only the half a person writes is reported.
        if (method.PartialDefinitionPart is not null || !IsLogMethod(method, attribute) || LoggerOf(method) is not { } logger)
            return;

        if (OwnerOf(logger) is ITypeParameterSymbol owner && SymbolEqualityComparer.Default.Equals(owner.ContainingSymbol, method.ContainingType))
            return;

        context.ReportDiagnostic(Diagnostic.Create(
            PlainLoggerRule,
            logger.Locations[0],
            method.ContainingType.Name,
            method.Name,
            logger.Type.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
    }

    private static void AnalyzeUse(OperationAnalysisContext context, IMethodSymbol method, INamedTypeSymbol attribute)
    {
        if (!IsLogMethod(method, attribute) || LoggerOf(method) is not { } logger || OwnerOf(logger) is not { } owner)
            return;

        if (owner.SpecialType != SpecialType.System_Object && owner.TypeKind is not (TypeKind.Interface or TypeKind.Dynamic))
            return;

        context.ReportDiagnostic(Diagnostic.Create(
            OwnerRule,
            (context.Operation.Syntax is InvocationExpressionSyntax call ? call.Expression : context.Operation.Syntax).GetLocation(),
            method.Name,
            owner.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)));
    }

    private static bool IsLogMethod(IMethodSymbol method, INamedTypeSymbol attribute) =>
        method.GetAttributes().Any(applied => SymbolEqualityComparer.Default.Equals(applied.AttributeClass, attribute));

    private static IParameterSymbol? LoggerOf(IMethodSymbol method) => method.Parameters.FirstOrDefault(parameter =>
        parameter.Type is INamedTypeSymbol { Name: "ILogger" } type &&
        string.Equals(type.ContainingNamespace?.ToDisplayString(), "Microsoft.Extensions.Logging", StringComparison.Ordinal));

    private static ITypeSymbol? OwnerOf(IParameterSymbol logger) =>
        logger.Type is INamedTypeSymbol { TypeArguments: [var owner] } ? owner : null;
}

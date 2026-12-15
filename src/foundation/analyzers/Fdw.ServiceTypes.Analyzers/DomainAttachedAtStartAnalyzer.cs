using System;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace Fdw.ServiceTypes.Analyzers;

/// <summary>
/// FDW077 (FDW-8314): a service type, service type collection or endpoint collection that builds a domain configuration provider declares it with
/// <c>AttachesAtStart&lt;T&gt;()</c>, where <c>T</c> is the provider's type or a type it derives from or implements (the service it is registered as).
/// </summary>
/// <remarks>
/// Why: a domain attaches its implementations where its provider is built, mostly inside a registration factory that cannot return the attach's
/// result. Without the declaration a refused attach (a child list with no save command, a configuration type with no mapper) is found only at the
/// domain's first save or read; with it the collection builds the provider at start and the host stops with the refusal. A static helper that builds
/// a provider for a service type to call is not one of the three owners, so it is not checked here: its callers declare it.
/// </remarks>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class DomainAttachedAtStartAnalyzer : DiagnosticAnalyzer
{
    /// <summary>The diagnostic id.</summary>
    public const string DiagnosticId = "FDW077";

    private const string Category = "Design";

    private static readonly DiagnosticDescriptor Rule = new DiagnosticDescriptor(
        DiagnosticId,
        "A domain provider a service type builds is declared to attach at start",
        "'{0}' builds the domain provider '{1}' but does not declare it with AttachesAtStart<T>() — declare the service it is registered as",
        Category,
        DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "A domain attaches its implementations where its provider is built, mostly inside a registration factory that cannot return the attach's result. AttachesAtStart<T>() makes the collection build the provider at start and return any attach it refused, so the host stops with the refusal instead of failing at the domain's first save or read.");

    /// <inheritdoc/>
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => ImmutableArray.Create(Rule);

    /// <inheritdoc/>
    public override void Initialize(AnalysisContext context)
    {
        if (context is null) return;

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSymbolStartAction(StartType, SymbolKind.NamedType);
    }

    private static void StartType(SymbolStartAnalysisContext context)
    {
        var owner = (INamedTypeSymbol)context.Symbol;
        if (!IsOwner(owner))
            return;

        var built = new ConcurrentBag<(INamedTypeSymbol Provider, Location Location)>();
        var declared = new ConcurrentBag<ITypeSymbol>();

        context.RegisterOperationAction(operationContext =>
        {
            if (operationContext.Operation is IObjectCreationOperation { Type: INamedTypeSymbol created } creation && IsDomainProvider(created))
                built.Add((created, creation.Syntax.GetLocation()));
        }, OperationKind.ObjectCreation);

        context.RegisterOperationAction(operationContext =>
        {
            if (operationContext.Operation is IInvocationOperation invocation
                && string.Equals(invocation.TargetMethod.Name, "AttachesAtStart", StringComparison.Ordinal)
                && invocation.TargetMethod.TypeArguments.Length == 1)
            {
                declared.Add(invocation.TargetMethod.TypeArguments[0]);
            }
        }, OperationKind.Invocation);

        context.RegisterSymbolEndAction(endContext =>
        {
            var declarations = declared.ToArray();
            foreach (var (provider, location) in built)
            {
                if (!declarations.Any(declaration => IsDeclaredBy(provider, declaration)))
                    endContext.ReportDiagnostic(Diagnostic.Create(Rule, location, owner.Name, provider.Name));
            }
        });
    }

    // The three types a host's start check walks: their declarations are checked at Initialize.
    private static bool IsOwner(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            var name = current.OriginalDefinition.Name;
            if (string.Equals(name, "ServiceTypeBase", StringComparison.Ordinal)
                || string.Equals(name, "ServiceTypeCollectionBase", StringComparison.Ordinal)
                || string.Equals(name, "EndpointTypeCollectionBase", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsDomainProvider(INamedTypeSymbol type)
    {
        for (var current = type.BaseType; current is not null; current = current.BaseType)
        {
            if (string.Equals(current.OriginalDefinition.Name, "DomainConfigurationProviderBase", StringComparison.Ordinal)
                && string.Equals(current.ContainingNamespace?.ToDisplayString(), "Fdw.Services.Configuration", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    // The declaration covers the provider when it is the provider's own type, a base of it, or an interface it implements: the service it is registered as.
    private static bool IsDeclaredBy(INamedTypeSymbol provider, ITypeSymbol declaration)
    {
        for (ITypeSymbol? current = provider; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, declaration))
                return true;
        }

        return provider.AllInterfaces.Any(implemented => SymbolEqualityComparer.Default.Equals(implemented, declaration));
    }
}

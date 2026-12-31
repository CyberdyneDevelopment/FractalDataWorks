using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.LogOwners;

/// <summary>Reads the logger types of <c>Microsoft.Extensions.Logging</c>.</summary>
internal static class LoggerTypes
{
    private const string Namespace = "Microsoft.Extensions.Logging";

    /// <summary>Whether <paramref name="type"/> is <c>ILogger</c>, with no owner.</summary>
    /// <param name="type">The type.</param>
    public static bool IsPlain(ITypeSymbol? type) => type is INamedTypeSymbol { Name: "ILogger", Arity: 0 } && IsLogging(type.ContainingNamespace);

    /// <summary>Whether <paramref name="type"/> is or implements <c>ILogger</c> and has no owner, as a test's own logger does.</summary>
    /// <param name="type">The type.</param>
    public static bool HasNoOwner(ITypeSymbol? type) => type is not null && OwnerOf(type) is null && (IsPlain(type) || type.AllInterfaces.Any(IsPlain));

    /// <summary>Whether <paramref name="type"/> is or implements <c>ILogger</c>, with an owner or without.</summary>
    /// <param name="type">The type.</param>
    public static bool IsLogger(ITypeSymbol? type) => HasNoOwner(type) || OwnerOf(type) is not null;

    /// <summary>The <c>T</c> of the <c>ILogger&lt;T&gt;</c> that <paramref name="type"/> is or implements; <see langword="null"/> when it has none.</summary>
    /// <param name="type">The type.</param>
    public static ITypeSymbol? OwnerOf(ITypeSymbol? type) => type is null
        ? null
        : (type is INamedTypeSymbol named ? type.AllInterfaces.Prepend(named) : type.AllInterfaces)
            .FirstOrDefault(candidate => candidate is { Name: "ILogger", Arity: 1 } && IsLogging(candidate.ContainingNamespace))?.TypeArguments[0];

    /// <summary>Whether <paramref name="symbol"/> is <c>NullLogger.Instance</c>, the null logger with no owner.</summary>
    /// <param name="symbol">The symbol.</param>
    public static bool IsPlainNullLogger(ISymbol? symbol) =>
        symbol is { Name: "Instance", ContainingType: { Name: "NullLogger", Arity: 0 } type } && IsLogging(type.ContainingNamespace.ContainingNamespace);

    /// <summary>The word <c>NullLogger</c> in an expression that reads its <c>Instance</c>; <see langword="null"/> when it is written another way.</summary>
    /// <param name="expression">The expression.</param>
    public static IdentifierNameSyntax? NullLoggerName(SyntaxNode expression) =>
        expression.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>().FirstOrDefault(word => string.Equals(word.Identifier.ValueText, "NullLogger", StringComparison.Ordinal));

    /// <summary>Whether <paramref name="type"/> has a <c>[MessageLogging]</c> method, so it is a Log class.</summary>
    /// <param name="type">The type.</param>
    public static bool IsLogClass(INamedTypeSymbol type) => type.GetMembers().OfType<IMethodSymbol>().Any(method => method.GetAttributes().Any(attribute =>
        attribute.AttributeClass is { Name: "MessageLoggingAttribute" } applied &&
        string.Equals(applied.ContainingNamespace.ToDisplayString(), "Fdw.MessageLogging", StringComparison.Ordinal)));

    private static bool IsLogging(INamespaceSymbol? found) => string.Equals(found?.ToDisplayString(), Namespace, StringComparison.Ordinal);
}

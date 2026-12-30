using System;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Fdw.Analyzers;

/// <summary>
/// Tells whether a type is a union that has <c>Fdw.Results.Failure</c> as one of its cases (FDW-7475): <c>Result</c>, <c>Result&lt;T&gt;</c>,
/// <c>Unsuccessful</c>, and an answer of another package that adds cases of its own, such as the <c>Evaluated&lt;TValue&gt;</c> of an <c>Evaluate</c>.
/// </summary>
/// <remarks>
/// Why by shape and not by name: such a union is declared where its other cases are, and these rules cannot list types of packages above them. The compiler
/// marks a union with <c>UnionAttribute</c> and gives it one constructor for each case, so a compiled union is recognised without parsing its declaration.
/// </remarks>
internal static class UnionOfFailure
{
    /// <summary>Whether <paramref name="type"/> is such a union.</summary>
    /// <param name="type">The type, constructed or not.</param>
    /// <returns>True when it is a union with the case <c>Failure</c>.</returns>
    public static bool Is(INamedTypeSymbol type) =>
        type is { TypeKind: TypeKind.Struct, OriginalDefinition: { } union } &&
        union.GetAttributes().Any(attribute => IsNamed(attribute.AttributeClass, "UnionAttribute", "System.Runtime.CompilerServices")) &&
        union.InstanceConstructors.Any(made => made.Parameters.Length == 1 && IsNamed(made.Parameters[0].Type, "Failure", "Fdw.Results"));

    private static bool IsNamed(ITypeSymbol? type, string name, string containingNamespace) =>
        type is not null &&
        string.Equals(type.Name, name, StringComparison.Ordinal) &&
        string.Equals(type.ContainingNamespace?.ToDisplayString(), containingNamespace, StringComparison.Ordinal);
}

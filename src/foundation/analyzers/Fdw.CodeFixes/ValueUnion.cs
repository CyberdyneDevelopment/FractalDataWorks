using Microsoft.CodeAnalysis;

namespace Fdw.CodeFixes;

/// <summary>Whether a type is the union <c>Result&lt;T&gt;</c> of Fdw.Results, the one result that carries a value (FDW-8772).</summary>
internal static class ValueUnion
{
    /// <summary>
    /// Says whether <paramref name="type"/> is <c>Result&lt;T&gt;</c>: its <c>Value</c> is the case it holds, and its payload is reached by
    /// <c>HasSucceeded(out var value)</c>. <c>Result</c> and <c>Unsuccessful</c> carry no payload, so they are not it.
    /// </summary>
    /// <param name="type">The declared type.</param>
    /// <param name="compilation">The compilation to find the union in.</param>
    /// <returns>Whether it is.</returns>
    public static bool Is(ITypeSymbol? type, Compilation compilation) =>
        type?.OriginalDefinition is { } original &&
        SymbolEqualityComparer.Default.Equals(original, compilation.GetTypeByMetadataName("Fdw.Results.Result`1"));
}

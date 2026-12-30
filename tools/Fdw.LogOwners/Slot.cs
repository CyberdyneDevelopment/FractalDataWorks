using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Fdw.LogOwners;

/// <summary>A place in the source that is declared as a plain <c>ILogger</c>: a field, property, parameter, local or a method's return value.</summary>
/// <param name="Key">The file and position of its declaration, which the symbols of every compilation share.</param>
/// <param name="Symbol">The symbol.</param>
/// <param name="TypeName">The word <c>ILogger</c> of its declared type; <see langword="null"/> where the type is worked out, as for <c>var</c>.</param>
/// <param name="Document">The document that declares it.</param>
internal sealed record Slot(string Key, ISymbol Symbol, SimpleNameSyntax? TypeName, DocumentId Document)
{
    /// <summary>Gets the method whose parameter it is; <see langword="null"/> for any other slot.</summary>
    public IMethodSymbol? Method => Symbol is IParameterSymbol { ContainingSymbol: IMethodSymbol method } ? method : null;
}

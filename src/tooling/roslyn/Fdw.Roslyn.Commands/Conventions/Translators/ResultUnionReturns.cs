using System;
using Microsoft.CodeAnalysis;

namespace Fdw.Roslyn.Commands.Conventions.Translators;

/// <summary>
/// Tells whether a method answers a result: <c>Result</c>, <c>Result&lt;T&gt;</c> or <c>Unsuccessful</c> of <c>Fdw.Results</c>, or a task of one.
/// </summary>
internal static class ResultUnionReturns
{
    /// <summary>Whether <paramref name="method"/> returns a result, or a <c>Task</c> or <c>ValueTask</c> of one.</summary>
    /// <param name="method">The method.</param>
    /// <returns><see langword="true"/> when the method answers a result.</returns>
    public static bool AnswersResult(IMethodSymbol method) =>
        IsResult(method.ReturnType) ||
        (method.ReturnType is INamedTypeSymbol { Name: "Task" or "ValueTask", TypeArguments: [var answered] } && IsResult(answered));

    private static bool IsResult(ITypeSymbol type) =>
        type is INamedTypeSymbol { Name: "Result" or "Unsuccessful", ContainingType: null } &&
        string.Equals(type.ContainingNamespace.ToDisplayString(), "Fdw.Results", StringComparison.Ordinal);
}

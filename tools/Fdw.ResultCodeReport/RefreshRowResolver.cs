using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Analyzers;
using Fdw.CodeFixes;
using Microsoft.CodeAnalysis;

namespace Fdw.ResultCodeReport;

/// <summary>
/// Says where a row of the moves file stands in the source (FDW-6097): which message or code it names, and which number that one carries now.
/// </summary>
/// <remarks>
/// Why this is a report fact and not part of the decision: the refresh recomputes every list from the source, where a renumbered message already
/// carries its new number, so what a row names changes nothing about what is rewritten. It says whether the renumbering has happened (so a row that
/// matches nothing, or still carries the old number, is seen), and a key that matches more than one member is reported as ambiguous with its
/// candidates and never resolved by picking one.
/// </remarks>
internal static class RefreshRowResolver
{
    /// <summary>Finds the row in the solution.</summary>
    /// <param name="solution">The solution.</param>
    /// <param name="row">The row.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Where the row stands, and the members that match an ambiguous row.</returns>
    public static async Task<(RefreshRowState State, List<string> Candidates)> Resolve(Solution solution, MoveRow row, CancellationToken cancellationToken)
    {
        var found = new List<(string Name, int? Number)>();
        foreach (var project in solution.Projects.Where(project => string.Equals(project.AssemblyName, row.Assembly, StringComparison.Ordinal)))
        {
            if (await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is { } compilation)
            {
                found.AddRange(row.Kind == MoveKind.Message ? Messages(compilation, row, cancellationToken) : Codes(compilation, row, cancellationToken));
            }
        }

        // Why distinct: a project that targets two frameworks is two projects of one assembly name, and one message is not two.
        var distinct = found.Distinct().ToList();
        if (distinct.Count == 0)
        {
            return (RefreshRowState.NotFound, []);
        }

        return distinct.Count > 1
            ? (RefreshRowState.Ambiguous, [.. distinct.Select(candidate => candidate.Name)])
            : (Classify(distinct[0].Number, row), []);
    }

    private static RefreshRowState Classify(int? number, MoveRow row) =>
        number == row.New ? RefreshRowState.Moved : number == row.Old ? RefreshRowState.NotMovedYet : RefreshRowState.OtherNumber;

    private static List<(string Name, int? Number)> Messages(Compilation compilation, MoveRow row, CancellationToken cancellationToken)
    {
        var symbols = ResultCodeSymbols.For(compilation);
        return [.. MethodsOf(compilation, row, cancellationToken).Select(method => (method.ToDisplayString(), symbols.MessageNumber(method)))];
    }

    // Why the id first: a row that carries a documentation id names that member and no other.
    private static List<IMethodSymbol> MethodsOf(Compilation compilation, MoveRow row, CancellationToken cancellationToken)
    {
        if (row.DocumentationId is { } id)
        {
            return DocumentationCommentId.GetFirstSymbolForDeclarationId(id, compilation) is IMethodSymbol named ? [named] : [];
        }

        if (row.Member is not { } member)
        {
            return [];
        }

        return
        [
            .. compilation.GetSymbolsWithName(name => string.Equals(name, row.Type, StringComparison.Ordinal), SymbolFilter.Type, cancellationToken)
                .OfType<INamedTypeSymbol>()
                .SelectMany(type => type.GetMembers(member))
                .OfType<IMethodSymbol>(),
        ];
    }

    // Why the collection is read from the option's own attribute: the row names the code class and its option, and the number of an option is
    // published by assembly attribute under the collection it belongs to (RefreshPublishedNumbers).
    private static List<(string Name, int? Number)> Codes(Compilation compilation, MoveRow row, CancellationToken cancellationToken)
    {
        var found = new List<(string Name, int? Number)>();
        foreach (var type in compilation.GetSymbolsWithName(name => string.Equals(name, row.Type, StringComparison.Ordinal), SymbolFilter.Type, cancellationToken).OfType<INamedTypeSymbol>())
        {
            foreach (var attribute in type.GetAttributes().Where(attribute => string.Equals(attribute.AttributeClass?.Name, "TypeOptionAttribute", StringComparison.Ordinal)))
            {
                if (attribute.ConstructorArguments is [{ Value: INamedTypeSymbol collection }, { Value: string option }] &&
                    string.Equals(option, row.Option, StringComparison.Ordinal))
                {
                    found.Add((type.ToDisplayString() + " (" + option + ")", RefreshPublishedNumbers.Of(compilation, collection, option)));
                }
            }
        }

        return found;
    }
}

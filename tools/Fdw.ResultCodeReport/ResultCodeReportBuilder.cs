using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Analyzers;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FindSymbols;

namespace Fdw.ResultCodeReport;

/// <summary>
/// Reads, from symbols, what a run of the result-code fix left on the interface and abstract members of a solution (FDW-5777).
/// </summary>
/// <remarks>
/// Why from symbols: a list the fix derived for a member with no body is a lower bound, and the diff of a run cannot say which
/// implementations are behind it or whether one outside the solution may exist. The lists are read with the analyzer's own
/// <c>DeclaredResultCodes</c> and compared with its own <c>ResultCodeSet</c>, so the rule is written once.
/// </remarks>
public static class ResultCodeReportBuilder
{
    /// <summary>Builds the rows for every interface member and abstract method of the solution that returns a result.</summary>
    /// <param name="solution">The solution; its projects must compile (see <see cref="Fdw.CodeFixes.WorkspaceReadiness"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rows, in the order of the member names.</returns>
    public static async Task<IReadOnlyList<ReportRow>> Build(Solution solution, CancellationToken cancellationToken)
    {
        var symbolsOf = new Dictionary<IAssemblySymbol, ResultCodeSymbols>(SymbolEqualityComparer.Default);
        var declaring = new List<(Project Project, Compilation Compilation, ResultCodeSymbols Symbols)>();
        foreach (var project in solution.Projects)
        {
            if (await project.GetCompilationAsync(cancellationToken).ConfigureAwait(false) is not { } compilation)
            {
                continue;
            }

            var symbols = ResultCodeSymbols.For(compilation);
            symbolsOf[compilation.Assembly] = symbols;
            declaring.Add((project, compilation, symbols));
        }

        var rows = new List<ReportRow>();
        foreach (var (project, compilation, symbols) in declaring.Where(entry => entry.Symbols.CanDeclare))
        {
            foreach (var member in Members(compilation.Assembly.GlobalNamespace, symbols))
            {
                rows.Add(await Row(project, member, symbols, symbolsOf, solution, cancellationToken).ConfigureAwait(false));
            }
        }

        return [.. rows.OrderBy(row => row.Member, StringComparer.Ordinal)];
    }

    private static async Task<ReportRow> Row(
        Project project,
        IMethodSymbol member,
        ResultCodeSymbols symbols,
        Dictionary<IAssemblySymbol, ResultCodeSymbols> symbolsOf,
        Solution solution,
        CancellationToken cancellationToken)
    {
        var kind = member.ContainingType.TypeKind == TypeKind.Interface ? "interface" : "abstract";
        var implementations = await Implementations(member, solution, cancellationToken).ConfigureAwait(false);
        var outside = Fdw.CodeFixes.ContractMembers.CanBeImplementedOutside(member);
        var name = member.ToDisplayString();
        if (DeclaredResultCodes.Own(member, symbols) is not { } own)
        {
            return new ReportRow(
                name,
                kind,
                project.Name,
                null,
                implementations.Count,
                [],
                false,
                outside,
                false,
                implementations.Count == 0 ? "declares no list, and no implementation is visible" : "declares no list");
        }

        var visible = ResultCodeSet.Empty;
        var namedByImplementations = new List<int>();
        var notInside = new List<string>();
        foreach (var implementation in implementations)
        {
            var known = symbolsOf.TryGetValue(implementation.ContainingAssembly, out var of);
            var list = known ? DeclaredResultCodes.Own(implementation, of!) : null;
            if (known)
            {
                namedByImplementations.AddRange(DeclaredResultCodes.NamedPositions(implementation, of!));
            }

            if (list is null)
            {
                notInside.Add(implementation.ToDisplayString() + " (declares no list)");
                continue;
            }

            visible = visible.Union(list);
            if (!own.Covers(list))
            {
                notInside.Add(implementation.ToDisplayString() + " (" + list + ")");
            }
        }

        return new ReportRow(
            name,
            kind,
            project.Name,
            own.ToString(),
            implementations.Count,
            notInside,
            implementations.Count > 0 && !visible.Covers(own),
            outside,
            namedByImplementations.Except(DeclaredResultCodes.NamedPositions(member, symbols)).Any(),
            null);
    }

    // Why both finders: an interface member is implemented and an abstract member is overridden.
    private static async Task<List<IMethodSymbol>> Implementations(IMethodSymbol member, Solution solution, CancellationToken cancellationToken)
    {
        var found = new Dictionary<IMethodSymbol, bool>(SymbolEqualityComparer.Default);
        foreach (var implementation in await SymbolFinder.FindImplementationsAsync(member, solution, null, cancellationToken).ConfigureAwait(false))
        {
            if (implementation is IMethodSymbol method)
            {
                found[method] = true;
            }
        }

        foreach (var overriding in await SymbolFinder.FindOverridesAsync(member, solution, null, cancellationToken).ConfigureAwait(false))
        {
            if (overriding is IMethodSymbol method)
            {
                found[method] = true;
            }
        }

        return [.. found.Keys.OrderBy(method => method.ToDisplayString(), StringComparer.Ordinal)];
    }

    private static IEnumerable<IMethodSymbol> Members(INamespaceSymbol container, ResultCodeSymbols symbols)
    {
        foreach (var type in container.GetTypeMembers().SelectMany(Nested))
        {
            foreach (var method in type.GetMembers().OfType<IMethodSymbol>())
            {
                if (method.MethodKind == MethodKind.Ordinary &&
                    method.IsAbstract &&
                    method.Locations.Any(location => location.IsInSource) &&
                    symbols.IsUnion(method.ReturnType) &&
                    !symbols.IsMachinery(method))
                {
                    yield return method;
                }
            }
        }

        foreach (var inner in container.GetNamespaceMembers().SelectMany(inner => Members(inner, symbols)))
        {
            yield return inner;
        }
    }

    private static IEnumerable<INamedTypeSymbol> Nested(INamedTypeSymbol type)
    {
        yield return type;
        foreach (var inner in type.GetTypeMembers().SelectMany(Nested))
        {
            yield return inner;
        }
    }
}

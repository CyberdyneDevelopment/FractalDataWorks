using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Fdw.Analyzers;

/// <summary>
/// Reads the result codes a method declares it can return, from <c>[ReturnsResultCodes]</c> and <c>[ReturnsResultCodeRange]</c>
/// on the method or, as a default, on its type (FDW-5476).
/// </summary>
internal static class DeclaredResultCodes
{
    /// <summary>
    /// The codes <paramref name="symbol"/> itself declares; <see langword="null"/> when it carries neither attribute. A member
    /// that carries the attribute with no code declares an empty list: it states it returns no failure code.
    /// </summary>
    public static ResultCodeSet? Of(ISymbol symbol, ResultCodeSymbols symbols)
    {
        List<(int First, int Last)>? ranges = null;
        foreach (var attribute in symbol.GetAttributes())
        {
            if (SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, symbols.ReturnsCodes))
            {
                ranges ??= [];
                AddCodes(attribute, ranges);
            }
            else if (SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, symbols.ReturnsRange) &&
                     Range(attribute) is { } range)
            {
                ranges ??= [];
                ranges.Add(range);
            }
        }

        return ranges is null ? null : ResultCodeSet.Of(ranges);
    }

    /// <summary>
    /// The codes <paramref name="method"/> declares: its own, and when it has none, those of its type as the default for its
    /// members. <see langword="null"/> when neither declares any.
    /// </summary>
    public static ResultCodeSet? Own(IMethodSymbol method, ResultCodeSymbols symbols)
    {
        var declared = Of(method, symbols);
        if (declared is not null)
        {
            return declared;
        }

        return Of(method.ContainingType, symbols);
    }

    /// <summary>
    /// The codes the returns of <paramref name="method"/> are held to: for a method that makes a message with no number of its own, the list it
    /// declares on itself (FDW-6005); for any other method, <see cref="Own"/>.
    /// </summary>
    /// <remarks>
    /// Why not the type's list for such a method: a type's list is the default of its members that return a result. A class whose results lie in
    /// wide bands would otherwise hand those bands to every check in it that picks one message, and its callers would read the bands.
    /// </remarks>
    public static ResultCodeSet? ForReturns(IMethodSymbol method, ResultCodeSymbols symbols) =>
        symbols.IsMessageHelper(method) ? Of(method, symbols) : Own(method, symbols);

    /// <summary>
    /// The names of the parameters <paramref name="method"/> declares it returns the codes of the arguments for, from every
    /// <c>[ReturnsCodesOfArgument]</c> on it, in the order written (FDW-5881). Empty when it declares none.
    /// </summary>
    public static List<string> NamedParameters(IMethodSymbol method, ResultCodeSymbols symbols)
    {
        var names = new List<string>();
        foreach (var attribute in method.GetAttributes())
        {
            if (!SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, symbols.ReturnsOfArgument) ||
                attribute.ConstructorArguments.Length != 1 ||
                attribute.ConstructorArguments[0].Kind != TypedConstantKind.Array)
            {
                continue;
            }

            foreach (var value in attribute.ConstructorArguments[0].Values)
            {
                if (value.Value is string name)
                {
                    names.Add(name);
                }
            }
        }

        return names;
    }

    /// <summary>
    /// The collection of named result codes that <paramref name="method"/> states for its string parameter <paramref name="name"/>: the
    /// <c>Collection</c> of the <c>[ReturnsCodesOfArgument]</c> that names it (FDW-6170). <see langword="null"/> when no attribute names the
    /// parameter with a collection.
    /// </summary>
    public static INamedTypeSymbol? NamedCollection(IMethodSymbol method, string name, ResultCodeSymbols symbols)
    {
        foreach (var attribute in method.GetAttributes())
        {
            if (!SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, symbols.ReturnsOfArgument) ||
                attribute.ConstructorArguments.Length != 1 ||
                attribute.ConstructorArguments[0].Kind != TypedConstantKind.Array ||
                !attribute.ConstructorArguments[0].Values.Any(value => string.Equals(value.Value as string, name, System.StringComparison.Ordinal)))
            {
                continue;
            }

            foreach (var argument in attribute.NamedArguments)
            {
                if (string.Equals(argument.Key, "Collection", System.StringComparison.Ordinal) && argument.Value.Value is INamedTypeSymbol collection)
                {
                    return collection;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The positions of the parameters <paramref name="method"/> names in <c>[ReturnsCodesOfArgument]</c>, ascending: a name that is not a
    /// parameter of the method has no position. An override may rename a parameter, so members are compared by position (FDW-5881).
    /// </summary>
    public static List<int> NamedPositions(IMethodSymbol method, ResultCodeSymbols symbols)
    {
        var positions = new List<int>();
        foreach (var name in NamedParameters(method, symbols))
        {
            foreach (var parameter in method.Parameters)
            {
                if (string.Equals(parameter.Name, name, System.StringComparison.Ordinal) && !positions.Contains(parameter.Ordinal))
                {
                    positions.Add(parameter.Ordinal);
                }
            }
        }

        positions.Sort();
        return positions;
    }

    /// <summary>
    /// The lists that bound <paramref name="method"/>: the list of the base member it overrides, and of each interface member it
    /// implements. What it declares must lie inside each.
    /// </summary>
    public static List<(IMethodSymbol Member, ResultCodeSet Codes)> Bounds(IMethodSymbol method, ResultCodeSymbols symbols)
    {
        var bounds = new List<(IMethodSymbol Member, ResultCodeSet Codes)>();

        for (var overridden = method.OverriddenMethod; overridden is not null; overridden = overridden.OverriddenMethod)
        {
            if (Own(overridden, symbols) is { } fromBase)
            {
                bounds.Add((overridden, fromBase));
                break;
            }
        }

        foreach (var explicitMember in method.ExplicitInterfaceImplementations)
        {
            if (Own(explicitMember, symbols) is { } fromExplicit)
            {
                bounds.Add((explicitMember, fromExplicit));
            }
        }

        var type = method.ContainingType;
        if (type.TypeKind == TypeKind.Interface)
        {
            return bounds;
        }

        foreach (var contract in type.AllInterfaces)
        {
            foreach (var member in contract.GetMembers(method.Name))
            {
                if (member is IMethodSymbol contractMethod &&
                    SymbolEqualityComparer.Default.Equals(type.FindImplementationForInterfaceMember(contractMethod), method) &&
                    Own(contractMethod, symbols) is { } fromContract)
                {
                    bounds.Add((contractMethod, fromContract));
                }
            }
        }

        return bounds;
    }

    /// <summary>The range attributes on <paramref name="symbol"/> that end before they start, and so declare nothing.</summary>
    public static List<AttributeData> EmptyRanges(ISymbol symbol, ResultCodeSymbols symbols)
    {
        var empty = new List<AttributeData>();
        foreach (var attribute in symbol.GetAttributes())
        {
            if (SymbolEqualityComparer.Default.Equals(attribute.AttributeClass, symbols.ReturnsRange) &&
                Range(attribute) is { } range &&
                range.Last < range.First)
            {
                empty.Add(attribute);
            }
        }

        return empty;
    }

    private static void AddCodes(AttributeData attribute, List<(int First, int Last)> ranges)
    {
        if (attribute.ConstructorArguments.Length != 1 || attribute.ConstructorArguments[0].Kind != TypedConstantKind.Array)
        {
            return;
        }

        foreach (var value in attribute.ConstructorArguments[0].Values)
        {
            if (value.Value is int code)
            {
                ranges.Add((code, code));
            }
        }
    }

    private static (int First, int Last)? Range(AttributeData attribute)
    {
        if (attribute.ConstructorArguments.Length == 2 &&
            attribute.ConstructorArguments[0].Value is int first &&
            attribute.ConstructorArguments[1].Value is int last)
        {
            return (first, last);
        }

        return null;
    }
}

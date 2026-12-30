using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;

namespace Fdw.Analyzers;

/// <summary>
/// The options of the type collections, found by the assembly attribute every assembly publishes for the options it declares (FDW-5811,
/// published by FDW-5893): <c>[assembly: DeclaredTypeOptionId(typeof(Collection), "Name", Id = "20010")]</c>. A named result code carries its
/// Id as the number of the failure made from it, so reading it is reading that number.
/// </summary>
/// <remarks>
/// Why one index per compilation over the source assembly and every reference: an option may be declared in another assembly than its
/// collection, and the attribute sits in the assembly that declares it. A name that is in no assembly, an option published with no number,
/// and a collection whose assembly publishes nothing (an older package) are three different answers, because they are three different
/// things to do about it.
/// </remarks>
internal sealed class NamedCodeIndex
{
    private const string AttributeName = "Fdw.Collections.Attributes.DeclaredTypeOptionIdAttribute";

    private static readonly ConditionalWeakTable<Compilation, NamedCodeIndex> Cache = new();

    private readonly Dictionary<INamedTypeSymbol, Dictionary<string, string?>> _options = new(SymbolEqualityComparer.Default);
    private readonly HashSet<IAssemblySymbol> _publishing = new(SymbolEqualityComparer.Default);

    private NamedCodeIndex(Compilation compilation)
    {
        Add(compilation.Assembly);
        foreach (var reference in compilation.SourceModule.ReferencedAssemblySymbols)
        {
            Add(reference);
        }
    }

    /// <summary>What a lookup found.</summary>
    internal enum Outcome
    {
        /// <summary>The option exists and its number is known.</summary>
        Found,

        /// <summary>The option exists and its number is not published, or is not an integer.</summary>
        NoNumber,

        /// <summary>No assembly publishes an option of that name for the collection, and the collection's own assembly publishes some.</summary>
        NotFound,

        /// <summary>The collection's own assembly publishes no option at all: an older package.</summary>
        NothingPublished,
    }

    /// <summary>Gets the index of <paramref name="compilation"/>.</summary>
    public static NamedCodeIndex For(Compilation compilation) => Cache.GetValue(compilation, static c => new NamedCodeIndex(c));

    /// <summary>Looks up the option <paramref name="name"/> of <paramref name="collection"/>.</summary>
    /// <param name="collection">The collection type the call is made on.</param>
    /// <param name="name">The option's name, as its TypeOption attribute states it.</param>
    /// <returns>What was found, and the number when it is known.</returns>
    public (Outcome Outcome, int Number) Find(INamedTypeSymbol collection, string name)
    {
        if (_options.TryGetValue(collection.OriginalDefinition, out var names) && names.TryGetValue(name, out var id))
        {
            return id is not null && int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                ? (Outcome.Found, number)
                : (Outcome.NoNumber, 0);
        }

        return _publishing.Contains(collection.ContainingAssembly) ? (Outcome.NotFound, 0) : (Outcome.NothingPublished, 0);
    }

    private static string? IdOf(AttributeData attribute)
    {
        foreach (var argument in attribute.NamedArguments)
        {
            if (string.Equals(argument.Key, "Id", StringComparison.Ordinal) && argument.Value.Value is string id)
            {
                return id;
            }
        }

        return null;
    }

    private void Add(IAssemblySymbol assembly)
    {
        foreach (var attribute in assembly.GetAttributes())
        {
            if (!string.Equals(attribute.AttributeClass?.ToDisplayString(), AttributeName, StringComparison.Ordinal) ||
                attribute.ConstructorArguments.Length != 2 ||
                attribute.ConstructorArguments[0].Value is not INamedTypeSymbol collection ||
                attribute.ConstructorArguments[1].Value is not string name)
            {
                continue;
            }

            _publishing.Add(assembly);
            if (!_options.TryGetValue(collection.OriginalDefinition, out var names))
            {
                _options[collection.OriginalDefinition] = names = new Dictionary<string, string?>(StringComparer.Ordinal);
            }

            names[name] = IdOf(attribute);
        }
    }
}

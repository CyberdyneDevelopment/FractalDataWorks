using System;
using System.Globalization;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace Fdw.ResultCodeReport;

/// <summary>
/// Reads the number a named result code carries from the assembly attribute every assembly publishes for the options it declares (FDW-6097):
/// <c>[assembly: DeclaredTypeOptionId(typeof(Collection), "Name", Id = "20010")]</c>.
/// </summary>
/// <remarks>
/// Why not the analyzers' own index: that file is judged by the rules of this project once it is linked here, and its enum of lookup outcomes is
/// an FDW017 and an FDW059. The refresh only needs the number, or none, so it asks for exactly that. An option that is not published, or published with
/// no number, answers none, and the row is reported as carrying another number.
/// </remarks>
internal static class RefreshPublishedNumbers
{
    private const string AttributeName = "Fdw.Collections.Attributes.DeclaredTypeOptionIdAttribute";

    /// <summary>The number the option of the collection is published with, in the source assembly or any it references.</summary>
    /// <param name="compilation">The compilation of the assembly the row names.</param>
    /// <param name="collection">The collection the option belongs to.</param>
    /// <param name="option">The option's name.</param>
    /// <returns>The number; null when no assembly publishes one for it.</returns>
    public static int? Of(Compilation compilation, INamedTypeSymbol collection, string option)
    {
        foreach (var assembly in compilation.SourceModule.ReferencedAssemblySymbols.Prepend(compilation.Assembly))
        {
            foreach (var attribute in assembly.GetAttributes())
            {
                if (Published(attribute, collection, option) is { } id &&
                    int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                {
                    return number;
                }
            }
        }

        return null;
    }

    // The Id of the attribute when it publishes this option of this collection; null for any other attribute or option.
    private static string? Published(AttributeData attribute, INamedTypeSymbol collection, string option) =>
        string.Equals(attribute.AttributeClass?.ToDisplayString(), AttributeName, StringComparison.Ordinal) &&
        attribute.ConstructorArguments is [{ Value: INamedTypeSymbol published }, { Value: string name }] &&
        SymbolEqualityComparer.Default.Equals(published.OriginalDefinition, collection.OriginalDefinition) &&
        string.Equals(name, option, StringComparison.Ordinal)
            ? attribute.NamedArguments.Where(argument => string.Equals(argument.Key, "Id", StringComparison.Ordinal)).Select(argument => argument.Value.Value as string).FirstOrDefault()
            : null;
}

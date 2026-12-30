using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Fdw.Collections.SourceGenerators.Shared;

/// <summary>
/// Decides whether a <c>[TypeOption]</c> or <c>[Implementation]</c> name can be the name of the member the
/// generators emit for the option, and keeps an option whose name cannot out of what they emit (FDW-9813).
/// </summary>
/// <remarks>
/// <para>
/// The rule: every Collections generator uses the option name, unchanged, as a C# identifier. It is the static
/// accessor on the collection, the extension method TypeOptionExtensionGenerator adds to the collection, and part of
/// that extension's class name and file name. No identifier is derived from the name: a name that is not an
/// identifier is an authoring error the generator reports (<c>TC016</c> for a TypeOption, <c>ST007</c> for a
/// ServiceType implementation), and nothing is emitted for that option. The same rule as <c>TC012</c> and
/// <c>ST006</c>, which refuse a name that collides with a member the collection generates for itself.
/// </para>
/// <para>
/// A name is an identifier when it is a valid C# identifier by Roslyn's own rule
/// (<see cref="SyntaxFacts.IsValidIdentifier(string)"/>: a letter or underscore, then letters, digits, underscores
/// and the other identifier characters C# allows) and is not a reserved C# keyword
/// (<see cref="SyntaxFacts.GetKeywordKind(string)"/>), which would need an <c>@</c> the generators do not write.
/// So <c>tenant</c>, <c>authorization_details</c> and <c>Open</c> are identifiers; <c>orchestration-node</c>,
/// <c>2fa</c>, <c>by name</c> and <c>class</c> are not.
/// </para>
/// <para>
/// Who reports: <c>TC016</c> is reported once per option by TypeOptionExtensionGenerator, which sees every
/// <c>[TypeOption]</c> class of the compilation it runs in, the same compilation as any collection generator that
/// could emit for that option. So the three TypeOption collection generators leave such an option out silently
/// (<see cref="KeepIdentifiers(ImmutableArray{TypeOptionModel})"/>). TypeOptionExtensionGenerator does not see
/// <c>[Implementation]</c>, so the three ServiceType collection generators report <c>ST007</c> themselves
/// (<see cref="KeepIdentifiers(SourceProductionContext, string, ImmutableArray{ImplementationModel})"/>).
/// </para>
/// </remarks>
internal static class OptionNameIdentifier
{
    /// <summary>
    /// Determines whether <paramref name="optionName"/> can be emitted as a C# identifier unchanged.
    /// </summary>
    /// <param name="optionName">The name given in the option's attribute.</param>
    /// <returns><see langword="true"/> when the name is a valid C# identifier and not a reserved keyword.</returns>
    public static bool IsIdentifier(string optionName) =>
        SyntaxFacts.IsValidIdentifier(optionName) && SyntaxFacts.GetKeywordKind(optionName) == SyntaxKind.None;

    /// <summary>
    /// The TypeOptions whose names are identifiers; the others are left out of what a collection generator emits.
    /// </summary>
    /// <param name="options">The options of one collection.</param>
    /// <returns>The options a collection generator may emit members for.</returns>
    /// <remarks>Reports nothing: TypeOptionExtensionGenerator reports <c>TC016</c> for each option left out.</remarks>
    public static ImmutableArray<TypeOptionModel> KeepIdentifiers(ImmutableArray<TypeOptionModel> options) =>
        options.Where(o => IsIdentifier(o.OptionName)).ToImmutableArray();

    /// <summary>
    /// The Implementations whose names are identifiers; each of the others is reported as <c>ST007</c> and left out
    /// of what a ServiceType collection generator emits.
    /// </summary>
    /// <param name="context">Where the diagnostics go.</param>
    /// <param name="collectionName">The collection's class name, for the message.</param>
    /// <param name="options">The Implementations of one collection.</param>
    /// <returns>The Implementations a ServiceType collection generator may emit members for.</returns>
    public static ImmutableArray<ImplementationModel> KeepIdentifiers(
        SourceProductionContext context,
        string collectionName,
        ImmutableArray<ImplementationModel> options)
    {
        foreach (var refused in options.Where(o => !IsIdentifier(o.OptionName)))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                TypeCollectionGeneratorDiagnostics.ImplementationNameNotIdentifier,
                Location.None,
                collectionName,
                refused.FullTypeName,
                refused.OptionName));
        }

        return options.Where(o => IsIdentifier(o.OptionName)).ToImmutableArray();
    }
}

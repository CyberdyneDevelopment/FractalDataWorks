using Microsoft.CodeAnalysis;

namespace Fdw.Collections.SourceGenerators.Shared;

#pragma warning disable RS2000 // Add analyzer diagnostic IDs to analyzer release

/// <summary>
/// Diagnostic descriptors for TypeCollection generators.
/// </summary>
internal static class TypeCollectionGeneratorDiagnostics
{
    public static readonly DiagnosticDescriptor IdHashCollision = new(
        id: "TC001",
        title: "Id Hash Collision",
        messageFormat: "Collection '{0}' has types with same generated Id ({1}): {2}",
        category: "TypeCollection",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Multiple TypeOptions have the same auto-generated Id hash. Consider using explicit Ids.");

    public static readonly DiagnosticDescriptor InterfaceNotImplemented = new(
        id: "TC002",
        title: "Interface Not Implemented",
        messageFormat: "Type '{0}' must implement '{1}' to be a TypeOption of '{2}'",
        category: "TypeCollection",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "TypeOption must implement the interface specified in the TypeCollection attribute.");

    public static readonly DiagnosticDescriptor NoTypeOptionsFound = new(
        id: "TC003",
        title: "No TypeOptions Found",
        messageFormat: "TypeCollection '{0}' has no TypeOptions",
        category: "TypeCollection",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "The TypeCollection has no discovered TypeOptions. Ensure TypeOptions reference this collection.");

    public static readonly DiagnosticDescriptor CollectionNotFound = new(
        id: "TC004",
        title: "Collection Not Found",
        messageFormat: "TypeOption '{0}' references collection '{1}' which was not found",
        category: "TypeCollection",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The TypeOption references a TypeCollection that doesn't exist or isn't accessible.");

    public static readonly DiagnosticDescriptor NoLookupProperties = new(
        id: "TC005",
        title: "No TypeLookup Properties",
        messageFormat: "TypeCollection '{0}' base type has no [TypeLookup] properties - only ById() and ByName() will be generated",
        category: "TypeCollection",
        defaultSeverity: DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "Consider adding [TypeLookup] attributes to base class properties for custom lookup methods.");

    public static readonly DiagnosticDescriptor DuplicateOptionName = new(
        id: "TC007",
        title: "Duplicate Option Name",
        messageFormat: "Collection '{0}' has multiple TypeOptions named '{1}': {2}",
        category: "TypeCollection",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "TypeOption names must be unique within a collection.");

    public static readonly DiagnosticDescriptor DuplicateLookupValue = new(
        id: "TC008",
        title: "Duplicate Lookup Value",
        messageFormat: "Collection '{0}' has multiple TypeOptions with {1} = '{2}': {3}",
        category: "TypeCollection",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "TypeLookup properties must have unique values within a collection to enable dictionary-based lookup.");

    // ServiceType-specific diagnostics
    public static readonly DiagnosticDescriptor ServiceTypeIdCollision = new(
        id: "ST001",
        title: "ServiceType Id Collision",
        messageFormat: "ServiceTypeCollection '{0}' has types with same generated Id ({1}): {2}",
        category: "ServiceType",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Multiple Implementations have the same auto-generated Id. This should be extremely rare with Guid.");

    public static readonly DiagnosticDescriptor ServiceTypeInterfaceNotImplemented = new(
        id: "ST002",
        title: "ServiceType Interface Not Implemented",
        messageFormat: "ServiceType '{0}' must implement both base class and interface (dual inheritance pattern)",
        category: "ServiceType",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "ServiceTypes require dual inheritance - both base class and interface must be implemented.");

    public static readonly DiagnosticDescriptor NoImplementationsFound = new(
        id: "ST003",
        title: "No Implementations Found",
        messageFormat: "ServiceTypeCollection '{0}' has no Implementations",
        category: "ServiceType",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "The ServiceTypeCollection has no discovered Implementations.");

    public static readonly DiagnosticDescriptor DuplicateServiceTypeName = new(
        id: "ST004",
        title: "Duplicate ServiceType Name",
        messageFormat: "ServiceTypeCollection '{0}' has multiple Implementations named '{1}': {2}",
        category: "ServiceType",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Implementation names must be unique within a collection.");

    public static readonly DiagnosticDescriptor DuplicateServiceTypeLookupValue = new(
        id: "ST005",
        title: "Duplicate ServiceType Lookup Value",
        messageFormat: "ServiceTypeCollection '{0}' has multiple Implementations with {1} = '{2}': {3}",
        category: "ServiceType",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "TypeLookup properties must have unique values within a collection to enable dictionary-based lookup.");

    // [Replaces] attribute diagnostics
    public static readonly DiagnosticDescriptor DuplicateReplacesTarget = new(
        id: "TC010",
        title: "Duplicate [Replaces] Target",
        messageFormat: "Multiple types replace '{0}': {1}. Only one replacement per original type is allowed.",
        category: "TypeCollection",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Two or more types declare [Replaces] targeting the same original type. Only one replacement is allowed.");

    public static readonly DiagnosticDescriptor ReplacedTypeNotFound = new(
        id: "TC011",
        title: "Replaced Type Not Found",
        messageFormat: "Type '{0}' declares [Replaces(typeof({1}))], but '{1}' was not found as a TypeOption in any referenced assembly. The replacement will be registered anyway.",
        category: "TypeCollection",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "The type targeted by [Replaces] was not found. The replacement type will still be registered.");

    public static readonly DiagnosticDescriptor ReservedImplementationName = new(
        id: "ST006",
        title: "Implementation Name Is Reserved",
        messageFormat: "Implementation '{0}' cannot be named '{1}': the generated collection already defines a member with that name. Rename the option.",
        category: "ServiceType",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Each Implementation gets a static accessor named after it, which would collide with a member the collection generates for itself (All, ByName, ById, ByCategory, Categories, GetMetadata, NotFound, RegisterMember). Reported here rather than left to the C# compiler, which would report a duplicate member inside generated code the author cannot open.");

    public static readonly DiagnosticDescriptor ReservedOptionName = new(
        id: "TC012",
        title: "TypeOption Name Is Reserved",
        messageFormat: "TypeOption '{0}' cannot be named '{1}': the generated collection already defines a member with that name. Rename the option.",
        category: "TypeCollection",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "Each TypeOption gets a static accessor named after it, which would collide with a member the collection generates for itself (All, ByName, ById, ByCategory, Categories, GetMetadata, NotFound, RegisterMember). Reported here rather than left to the C# compiler, which would report a duplicate member inside generated code the author cannot open.");

    public static readonly DiagnosticDescriptor OptionNameNotIdentifier = new(
        id: "TC016",
        title: "TypeOption Name Is Not A C# Identifier",
        messageFormat: "Collection '{0}': TypeOption '{1}' is named '{2}', which is not a C# identifier, so no member can be generated for it. Rename the option: letters, digits and underscores, not starting with a digit, and not a C# keyword.",
        category: "TypeCollection",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The generators use a TypeOption's name, unchanged, as the name of the members they emit for it: the static accessor on the collection and the extension method TypeOptionExtensionGenerator adds (FDW-9813). A name such as 'orchestration-node' cannot be a member name, so the generator emits nothing for the option and reports this instead of leaving the C# compiler to report errors inside generated code the author cannot open. Reported once, by TypeOptionExtensionGenerator.");

    public static readonly DiagnosticDescriptor ImplementationNameNotIdentifier = new(
        id: "ST007",
        title: "Implementation Name Is Not A C# Identifier",
        messageFormat: "ServiceTypeCollection '{0}': Implementation '{1}' is named '{2}', which is not a C# identifier, so no member can be generated for it. Rename the option: letters, digits and underscores, not starting with a digit, and not a C# keyword.",
        category: "ServiceType",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        description: "The ServiceType collection generators use an Implementation's name, unchanged, as the name of the static accessor they emit for it (FDW-9813). A name such as 'orchestration-node' cannot be a member name, so the generator emits nothing for the Implementation and reports this instead of leaving the C# compiler to report errors inside generated code the author cannot open.");

    public static readonly DiagnosticDescriptor DeclaredIdUnreadable = new(
        id: "TC013",
        title: "TypeOption Id Cannot Be Read",
        messageFormat: "Collection '{0}': the Id TypeOption '{1}' declares cannot be read at compile time ({2}), so it is not checked against the other options' Ids",
        category: "TypeCollection",
        defaultSeverity: DiagnosticSeverity.Info,
        isEnabledByDefault: true,
        description: "TC008 refuses two options of one collection that declare the same Id (FDW-4045). It reads the Id by following the option's constructor chain to the parameter marked [TypeOptionId], passing constants through. An Id computed at run time, or passed through a base compiled into another assembly that marks no parameter, cannot be read; such a duplicate still throws when the collection freezes at first use.");

    // NotFound sentinel diagnostics
    public static readonly DiagnosticDescriptor UnknownConstructorParameterType = new(
        id: "TC009",
        title: "NotFound Sentinel Cannot Build A Constructor Parameter",
        messageFormat: "Collection '{0}': the option base constructor the NotFound sentinel calls has parameter '{1}' of type '{2}', which the sentinel can only pass null to. Use a type the sentinel can build (a string, number, array, read-only collection, enum or struct), declare it nullable, or make it an abstract member the options override.",
        category: "TypeCollection",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Every collection kind generates a NotFound sentinel that derives from the option base and calls its protected constructor with the fewest parameters, in the collection's static initializer. A parameter it cannot build is passed null; a base that rejects null throws there and stops every host that touches the collection (FDW-2931). Release builds treat this warning as an error.");
}

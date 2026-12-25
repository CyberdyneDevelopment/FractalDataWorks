using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using Fdw.Collections.SourceGenerators.Shared;

namespace Fdw.Collections.SourceGenerators;

/// <summary>
/// Generator for immutable ServiceTypeCollections using FrozenDictionary.
/// </summary>
[Generator]
public class ServiceTypeCollectionGenerator : IIncrementalGenerator
{
    private const string AttributeName = "Fdw.Collections.ServiceTypeCollectionAttribute";

    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        // Discover [ServiceTypeCollection] classes
        var collectionsProvider = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                AttributeName,
                predicate: static (node, _) => node is ClassDeclarationSyntax,
                transform: ExtractCollectionModel)
            .Where(static m => m != null)
            .Select(static (m, _) => m!.Value);

        // Discover all Implementations
        var optionsProvider = context.CompilationProvider
            .Combine(collectionsProvider.Collect())
            .Select(static (pair, _) =>
            {
                var (compilation, collections) = pair;
                var restrictToCurrentCompilation = collections.Any(c => c.RestrictToCurrentCompilation);
                return ImplementationDiscovery.DiscoverAll(compilation, restrictToCurrentCompilation);
            });

        // Combine collections, options, and compilation for abstract member extraction
        var combinedProvider = collectionsProvider.Collect()
            .Combine(optionsProvider)
            .Combine(context.CompilationProvider);

        context.RegisterSourceOutput(combinedProvider, Execute);
    }

    // Attribute parameter extraction via Roslyn — sequential symbol inspection
#pragma warning disable FDW006, FDW007
    private static ServiceTypeCollectionModel? ExtractCollectionModel(
        GeneratorAttributeSyntaxContext context,
        CancellationToken ct)
    {
        var classSymbol = (INamedTypeSymbol)context.TargetSymbol;
        var attribute = context.Attributes[0];

        if (attribute.ConstructorArguments.Length < 3)
            return null;

        var baseType = attribute.ConstructorArguments[0].Value as ITypeSymbol;
        var interfaceType = attribute.ConstructorArguments[1].Value as ITypeSymbol;
        var collectionType = attribute.ConstructorArguments[2].Value as ITypeSymbol;

        if (baseType == null || interfaceType == null || collectionType == null)
            return null;

        // Handle unbound generics by extracting closed types from the class's base type
        // The base class (ServiceTypeCollectionBase<TBase, TInterface, ...>) has the closed generic types
        var resolvedBaseType = ResolveClosedGenericType(baseType, classSymbol, 0);
        var resolvedInterfaceType = ResolveClosedGenericType(interfaceType, classSymbol, 1);

        // Extract optional parent collection and name (constructor args 3 and 4)
        var parentCollection = attribute.ConstructorArguments.Length > 3
            ? attribute.ConstructorArguments[3].Value as ITypeSymbol
            : null;
        var childName = attribute.ConstructorArguments.Length > 4
            ? attribute.ConstructorArguments[4].Value?.ToString()
            : null;

        // Extract named arguments using helper
        var restrictToCurrentCompilation = CodeGeneration.GetNamedArgument(attribute.NamedArguments, "RestrictToCurrentCompilation", false);
        var serviceInterface = CodeGeneration.GetNamedArgument<ITypeSymbol>(attribute.NamedArguments, "ServiceInterface");
        var configurationInterface = CodeGeneration.GetNamedArgument<ITypeSymbol>(attribute.NamedArguments, "ConfigurationInterface");
        var configurationType = CodeGeneration.GetNamedArgument<ITypeSymbol>(attribute.NamedArguments, "ConfigurationType");
        var providerType = CodeGeneration.GetNamedArgument<ITypeSymbol>(attribute.NamedArguments, "ProviderType");
        var providerInterface = CodeGeneration.GetNamedArgument<ITypeSymbol>(attribute.NamedArguments, "ProviderInterface");
        var serviceCategory = CodeGeneration.GetNamedArgument<string>(attribute.NamedArguments, "ServiceCategory");

        var baseConstructorParams = ExtractBaseConstructorParameters(baseType);


        return new ServiceTypeCollectionModel(
            ClassName: classSymbol.Name,
            Namespace: classSymbol.ContainingNamespace.ToDisplayString(),
            FullName: classSymbol.ToDisplayString(),
            BaseTypeName: resolvedBaseType,
            InterfaceTypeName: resolvedInterfaceType,
            MatchKey: ImplementationDiscovery.GetMatchKey(collectionType),
            Kind: CollectionKind.Immutable,
            RestrictToCurrentCompilation: restrictToCurrentCompilation,
            ParentCollectionMatchKey: parentCollection != null ? ImplementationDiscovery.GetMatchKey(parentCollection) : null,
            ChildName: childName,
            ServiceInterfaceTypeName: serviceInterface?.ToDisplayString(),
            ConfigurationInterfaceTypeName: configurationInterface?.ToDisplayString(),
            ConfigurationTypeName: configurationType?.ToDisplayString(),
            ProviderTypeName: providerType?.ToDisplayString(),
            ProviderInterfaceTypeName: providerInterface?.ToDisplayString(),
            ServiceCategory: serviceCategory,
            BaseConstructorParameters: baseConstructorParams
        );
    }
#pragma warning restore FDW006, FDW007

    private static ImmutableArray<ParameterModel> ExtractBaseConstructorParameters(ITypeSymbol baseType)
    {
        return CodeGeneration.ExtractSentinelConstructorParameters(baseType as INamedTypeSymbol);
    }

    /// <summary>
    /// Resolves an unbound generic type to its closed form from the class's base type.
    /// When the attribute contains an unbound generic, we need the closed generic
    /// from the class's base type (ServiceTypeCollectionBase).
    /// </summary>
    private static string ResolveClosedGenericType(ITypeSymbol attributeType, INamedTypeSymbol classSymbol, int typeArgumentIndex)
    {
        // If not an unbound generic, return as-is
        if (attributeType is not INamedTypeSymbol namedType || !namedType.IsUnboundGenericType)
        {
            return attributeType.ToDisplayString();
        }

        // Find the ServiceTypeCollectionBase<...> base class
        var current = classSymbol.BaseType;
        while (current != null)
        {
            if (current.Name.StartsWith("ServiceTypeCollectionBase", StringComparison.Ordinal) &&
                current.TypeArguments.Length > typeArgumentIndex)
            {
                return current.TypeArguments[typeArgumentIndex].ToDisplayString();
            }

            current = current.BaseType;
        }

        // Fallback to original if we can't resolve
        return attributeType.ToDisplayString();
    }

    private static void Execute(
        SourceProductionContext context,
        ((ImmutableArray<ServiceTypeCollectionModel> Collections, ImmutableArray<ImplementationModel> Options) Data, Compilation Compilation) source)
    {
        var (collections, allOptions) = source.Data;
        var compilation = source.Compilation;

        var replacementMap = ReplacesDiscovery.BuildReplacementMap(compilation, context);

        foreach (var collection in collections)
        {
            var options = allOptions
                .Where(o => string.Equals(o.CollectionMatchKey, collection.MatchKey, StringComparison.Ordinal))
                .ToImmutableArray();

            // A name that is not a C# identifier gets no member, and is reported as ST007 (FDW-9813)
            options = OptionNameIdentifier.KeepIdentifiers(context, collection.ClassName, options);

            options = ReplacesDiscovery.FilterReplacedImplementations(options, replacementMap, context);

            // Find child collections for this parent
            var childCollections = collections
                .Where(c => string.Equals(c.ParentCollectionMatchKey, collection.MatchKey, StringComparison.Ordinal) && c.ChildName != null)
                .Select(c => new ChildCollectionModel(c.ChildName!, c.FullName, c.ClassName))
                .ToImmutableArray();

            // Validate (but don't error on empty - that's expected for abstractions packages)
            ValidateOptions(context, collection, options);

            if (CodeGeneration.GeneratesNotFound(options.Select(o => o.OptionName)))
                CodeGeneration.ReportSentinelHostileParameters(context, collection.ClassName, collection.BaseConstructorParameters);

            // Look up the type symbols to extract abstract members
            var baseTypeSymbol = compilation.GetTypeByMetadataName(collection.BaseTypeName)
                ?? CodeGeneration.GetTypeByFullName(compilation, collection.BaseTypeName);
            var interfaceTypeSymbol = compilation.GetTypeByMetadataName(collection.InterfaceTypeName)
                ?? CodeGeneration.GetTypeByFullName(compilation, collection.InterfaceTypeName);

            var abstractMembers = CodeGeneration.ExtractAbstractMembers(baseTypeSymbol, interfaceTypeSymbol);

            // Detect user-declared partial NotFound class members
            var userDeclaredMembers = DetectUserDeclaredNotFoundMembers(compilation, collection);

            var code = GenerateCode(collection, options, childCollections, abstractMembers, userDeclaredMembers);
            context.AddSource(
                $"{collection.ClassName}.ServiceTypeCollection.g.cs",
                SourceText.From(code, Encoding.UTF8));

        }
    }

    private static void ValidateOptions(
        SourceProductionContext context,
        ServiceTypeCollectionModel collection,
        ImmutableArray<ImplementationModel> options)
    {
        // Empty collections are valid - Implementations may be added in other packages
        if (options.Length == 0)
        {
            return;
        }

        // Check for Id collisions (extremely rare with Guids)
        // Check for names the generated collection already uses for its own members
        foreach (var reserved in options.Where(o => ReservedMemberNames.IsReserved(o.OptionName)))
        {
            context.ReportDiagnostic(Diagnostic.Create(
                TypeCollectionGeneratorDiagnostics.ReservedImplementationName,
                Location.None,
                reserved.FullTypeName,
                reserved.OptionName));
        }

        var idGroups = options.GroupBy(o => o.GeneratedId)
            .Where(g => g.Count() > 1)
            .ToList();

        foreach (var collision in idGroups)
        {
            var types = string.Join(", ", collision.Select(o => o.FullTypeName));
            context.ReportDiagnostic(Diagnostic.Create(
                TypeCollectionGeneratorDiagnostics.ServiceTypeIdCollision,
                Location.None,
                collection.ClassName,
                collision.Key,
                types));
        }

        // Check for name duplicates
        var nameGroups = options.GroupBy(o => o.OptionName, StringComparer.Ordinal)
            .Where(g => g.Count() > 1)
            .ToList();

        foreach (var duplicate in nameGroups)
        {
            var types = string.Join(", ", duplicate.Select(o => o.FullTypeName));
            context.ReportDiagnostic(Diagnostic.Create(
                TypeCollectionGeneratorDiagnostics.DuplicateServiceTypeName,
                Location.None,
                collection.ClassName,
                duplicate.Key,
                types));
        }

        // Check for duplicate lookup property values
        ValidateLookupPropertyValues(context, collection.ClassName, options);
    }

    private static void ValidateLookupPropertyValues(
        SourceProductionContext context,
        string collectionName,
        ImmutableArray<ImplementationModel> options)
    {
        if (options.Length == 0)
            return;

        var lookupProps = options[0].LookupProperties;

        foreach (var prop in lookupProps)
        {
            if (string.Equals(prop.PropertyName, "Id", StringComparison.Ordinal) ||
                string.Equals(prop.PropertyName, "Name", StringComparison.Ordinal))
                continue;

            var valueGroups = options
                .Select(o => (Option: o, Value: o.LookupProperties
                    .FirstOrDefault(p => string.Equals(p.PropertyName, prop.PropertyName, StringComparison.Ordinal))
                    .ExtractedValue))
                .Where(x => x.Value != null)
                .GroupBy(x => x.Value, StringComparer.Ordinal)
                .Where(g => g.Count() > 1)
                .ToList();

            foreach (var duplicate in valueGroups)
            {
                var types = string.Join(", ", duplicate.Select(x => x.Option.FullTypeName));
                context.ReportDiagnostic(Diagnostic.Create(
                    TypeCollectionGeneratorDiagnostics.DuplicateServiceTypeLookupValue,
                    Location.None,
                    collectionName,
                    prop.PropertyName,
                    duplicate.Key,
                    types));
            }
        }
    }

    private static string GenerateCode(
        ServiceTypeCollectionModel collection,
        ImmutableArray<ImplementationModel> options,
        ImmutableArray<ChildCollectionModel> childCollections,
        ImmutableArray<AbstractMemberModel> abstractMembers,
        HashSet<string>? userDeclaredMembers = null)
    {
        var sb = new StringBuilder();
        var namespaces = new HashSet<string>(StringComparer.Ordinal)
        {
            "System",
            "System.Collections.Generic",
            "System.Runtime.CompilerServices",
            "System.Linq",
            "System.Threading",
            "Microsoft.Extensions.Configuration",
            "Microsoft.Extensions.DependencyInjection",
            "Microsoft.Extensions.DependencyInjection.Extensions",
            "Microsoft.Extensions.Hosting",
            "Microsoft.Extensions.Logging",
            "Fdw.Collections",
            "Fdw.Configuration.Abstractions",
            "Fdw.ServiceTypes",
            "Fdw.ServiceTypes.Logging",
            "Fdw.Types"
        };

        var netstandardNamespaces = new HashSet<string>(StringComparer.Ordinal)
        {
            "System.Collections.Immutable"
        };
        var modernNamespaces = new HashSet<string>(StringComparer.Ordinal)
        {
            "System.Collections.Frozen"
        };

        // Build the class body first, then prepend usings
        var bodySb = new StringBuilder();
        bodySb.AppendLine($"namespace {collection.Namespace}");
        bodySb.AppendLine("{");
        bodySb.AppendLine($"    partial class {collection.ClassName}");
        bodySb.AppendLine("    {");

        // Hands the base class this collection's own name, since a static base method has no way to
        // ask which concrete class called it. A field initializer runs for every partial declaration
        // of the type, so this is set before the type's own static constructor -- and so before any
        // phase can run -- regardless of which file declares that constructor.
        bodySb.AppendLine("        [System.Diagnostics.CodeAnalysis.SuppressMessage(\"Style\", \"IDE0052\", Justification = \"The call, not the value, is what matters here.\")]");
        bodySb.AppendLine($"        private static readonly string _collectionTypeNameRegistration = RegisterCollectionTypeName(\"{collection.ClassName}\");");
        bodySb.AppendLine();

        // Lookup dictionaries from [TypeLookup] attributes
        var lookupGroups = options
            .SelectMany(o => o.LookupProperties)
            .GroupBy(p => p.MethodName, StringComparer.Ordinal)
            .ToList();

        // === DEFERRED FREEZE PATTERN ===

        // Pending registrations list - uses non-generic IServiceType for cross-assembly compatibility
        bodySb.AppendLine("        // Pending registrations (before freeze)");
        bodySb.AppendLine("        private static readonly object _lookupGate = new();");
        bodySb.AppendLine();


        // Nullable frozen dictionaries
        bodySb.AppendLine("        // Frozen dictionaries (populated on first access)");
        bodySb.AppendLine("#if NETSTANDARD2_0");
        bodySb.AppendLine($"        private static ImmutableDictionary<Guid, {collection.InterfaceTypeName}>? _all;");
        bodySb.AppendLine("#else");
        bodySb.AppendLine($"        private static FrozenDictionary<Guid, {collection.InterfaceTypeName}>? _all;");
        bodySb.AppendLine("#endif");

        foreach (var group in lookupGroups)
        {
            var prop = group.First();
            var fieldName = $"_{CodeGeneration.ToCamelCase(group.Key)}";
            bodySb.AppendLine("#if NETSTANDARD2_0");
            bodySb.AppendLine($"        private static ImmutableDictionary<{prop.PropertyType}, {collection.InterfaceTypeName}>? {fieldName};");
            bodySb.AppendLine("#else");
            bodySb.AppendLine($"        private static FrozenDictionary<{prop.PropertyType}, {collection.InterfaceTypeName}>? {fieldName};");
            bodySb.AppendLine("#endif");
        }
        bodySb.AppendLine();

        bodySb.AppendLine("        [ModuleInitializer]");
        bodySb.AppendLine($"        internal static void RegisterDiscoveredOptions()");
        bodySb.AppendLine("        {");
        bodySb.AppendLine("            // Register options discovered at compile time in this assembly");
        foreach (var option in options)
        {
            bodySb.AppendLine($"            RegisterMember(new {option.FullTypeName}());");
        }
        bodySb.AppendLine("        }");
        bodySb.AppendLine();

        // EnsureFrozen method
        bodySb.AppendLine("        /// <summary>");
        bodySb.AppendLine("        /// Builds this collection's typed lookup dictionaries from the base registry.");
        bodySb.AppendLine("        /// </summary>");
        bodySb.AppendLine("        private static void EnsureLookups()");
        bodySb.AppendLine("        {");
        bodySb.AppendLine("            if (global::System.Threading.Volatile.Read(ref _all) != null) return;");
        bodySb.AppendLine();
        bodySb.AppendLine("            lock (_lookupGate)");
        bodySb.AppendLine("            {");
        bodySb.AppendLine("                if (_all != null) return;");
        bodySb.AppendLine();
        bodySb.AppendLine($"                var items = global::System.Linq.Enumerable.ToArray(global::System.Linq.Enumerable.Cast<{collection.InterfaceTypeName}>(Options));");
        bodySb.AppendLine();
        // Why _all is assigned last, and through Volatile.Write (FDW-9830): _all is the guard of the lock-free fast path above, so a thread that reads it non-null goes on to
        // read the other dictionaries without the lock. Assigned first, as it was, it let a second thread past the guard while ByName's dictionary was still null (a
        // NullReferenceException in ByName, seen in a test project that touches the collection from parallel tests). TypeCollectionGenerator already sets its guard last.
        bodySb.AppendLine("#if NETSTANDARD2_0");
        bodySb.AppendLine("                var all = items.ToImmutableDictionary(x => KeyOf(x));");
        foreach (var group in lookupGroups)
        {
            var prop = group.First();
            var fieldName = $"_{CodeGeneration.ToCamelCase(group.Key)}";
            bodySb.AppendLine($"                {fieldName} = items.ToImmutableDictionary(x => x.{prop.PropertyName});");
        }
        bodySb.AppendLine("#else");
        bodySb.AppendLine("                var all = items.ToFrozenDictionary(x => KeyOf(x));");
        foreach (var group in lookupGroups)
        {
            var prop = group.First();
            var fieldName = $"_{CodeGeneration.ToCamelCase(group.Key)}";
            bodySb.AppendLine($"                {fieldName} = items.ToFrozenDictionary(x => x.{prop.PropertyName});");
        }
        bodySb.AppendLine("#endif");
        bodySb.AppendLine("                // _all is the guard of the lock-free fast path: it is published last, after every other lookup.");
        bodySb.AppendLine("                global::System.Threading.Volatile.Write(ref _all, all);");
        bodySb.AppendLine("            }");
        bodySb.AppendLine("        }");
        bodySb.AppendLine();

        // A member is keyed by a Guid hashed from its fully-qualified type name - the same derivation
        // ServiceTypeBase uses for its own Id - rather than by reading the member's Id property. A member
        // of a ServiceTypeCollection need not be a service type (an endpoint collection is keyed by int as
        // a TypeOption), and reading its Id forced such members to carry a second, Guid identity (FDW-919).
        bodySb.AppendLine("        /// <summary>The key a member is stored under: a Guid hashed from its fully-qualified type name.</summary>");
        bodySb.AppendLine($"        private static System.Guid KeyOf({collection.InterfaceTypeName} member)");
        bodySb.AppendLine("            => global::Fdw.Collections.OptionId.Derive(member.GetType().FullName");
        bodySb.AppendLine($"                ?? throw new System.InvalidOperationException(\"A member of {collection.ClassName} has no fully-qualified type name to key it by.\"));");
        bodySb.AppendLine();

        // Find the ById lookup for static accessors
        var byIdLookup = lookupGroups.FirstOrDefault(g => string.Equals(g.Key, "ById", StringComparison.Ordinal));
        var byIdFieldName = byIdLookup != null ? $"_{CodeGeneration.ToCamelCase(byIdLookup.Key)}" : "_all";

        // Static property accessors (singleton) - only for compile-time discovered options
        foreach (var option in options)
        {
            var fieldName = $"_option{CodeGeneration.ToPascalCase(option.OptionName)}";
            bodySb.AppendLine($"        private static {option.FullTypeName}? {fieldName};");
            bodySb.AppendLine($"        /// <summary>Gets the {option.OptionName} singleton instance.</summary>");
            bodySb.AppendLine($"        public static {option.FullTypeName} {option.OptionName}");
            bodySb.AppendLine("        {");
            bodySb.AppendLine("            get");
            bodySb.AppendLine("            {");
            bodySb.AppendLine("                EnsureLookups();");
            // _all is keyed by KeyOf; a [TypeLookup("ById")] dictionary is keyed by the members' own Id.
            var accessorKey = byIdLookup != null ? $"new {option.FullTypeName}().Id" : $"KeyOf(new {option.FullTypeName}())";
            bodySb.AppendLine($"                return {fieldName} ??= ({option.FullTypeName}){byIdFieldName}![{accessorKey}];");
            bodySb.AppendLine("            }");
            bodySb.AppendLine("        }");
            bodySb.AppendLine();

            // Method overloads for parameterized constructors
            foreach (var ctor in option.Constructors.Where(c => c.HasParameters))
            {
                var parameters = string.Join(", ",
                    ctor.Parameters.Select(p =>
                        p.HasDefaultValue
                            ? $"{p.Type} {p.Name} = {p.DefaultValue}"
                            : $"{p.Type} {p.Name}"));

                var arguments = string.Join(", ",
                    ctor.Parameters.Select(p => p.Name));

                bodySb.AppendLine($"        /// <summary>Creates a new instance of {option.OptionName} with the specified parameters.</summary>");
                bodySb.AppendLine($"        public static {option.FullTypeName} {option.OptionName}({parameters}) =>");
                bodySb.AppendLine($"            new {option.FullTypeName}({arguments});");
                bodySb.AppendLine();
            }
        }

        // Lookup methods from [TypeLookup] - now call EnsureFrozen
        foreach (var group in lookupGroups)
        {
            var prop = group.First();
            var fieldName = $"_{CodeGeneration.ToCamelCase(group.Key)}";

            bodySb.AppendLine($"        /// <summary>Looks up a service type by {prop.PropertyName}. Returns NotFound if not found.</summary>");
            bodySb.AppendLine($"        /// <remarks>Auto-generated by <c>ServiceTypeCollectionGenerator</c>. To override, define a static method");
            bodySb.AppendLine($"        /// with this exact signature in the partial class — the generator will detect it and skip generation.</remarks>");
            bodySb.AppendLine($"        public static {collection.InterfaceTypeName} {group.Key}({prop.PropertyType} value)");
            bodySb.AppendLine("        {");
            bodySb.AppendLine("            EnsureLookups();");
            bodySb.AppendLine($"            return {fieldName}!.TryGetValue(value, out var result) ? result : NotFound;");
            bodySb.AppendLine("        }");
            bodySb.AppendLine();
        }

        if (!lookupGroups.Any(g => string.Equals(g.Key, "ByName", StringComparison.Ordinal)))
        {
            bodySb.AppendLine($"        /// <summary>Looks up a service type by name. Returns NotFound if not found.</summary>");
            bodySb.AppendLine($"        /// <remarks>Auto-generated by <c>ServiceTypeCollectionGenerator</c>. To override, define a static method");
            bodySb.AppendLine($"        /// with this exact signature in the partial class — the generator will detect it and skip generation.</remarks>");
            bodySb.AppendLine($"        public static {collection.InterfaceTypeName} ByName(string? name)");
            bodySb.AppendLine("        {");
            bodySb.AppendLine("            if (string.IsNullOrEmpty(name)) return NotFound;");
            bodySb.AppendLine("            EnsureLookups();");
            bodySb.AppendLine("            foreach (var item in _all!.Values)");
            bodySb.AppendLine("            {");
            bodySb.AppendLine("                if (string.Equals(item.Name, name, StringComparison.Ordinal))");
            bodySb.AppendLine("                    return item;");
            bodySb.AppendLine("            }");
            bodySb.AppendLine("            return NotFound;");
            bodySb.AppendLine("        }");
            bodySb.AppendLine();
        }

        // All method - now returns frozen dictionary after EnsureFrozen
        bodySb.AppendLine($"        /// <summary>Gets all registered service types keyed by Id.</summary>");
        bodySb.AppendLine($"        /// <remarks>Auto-generated by <c>ServiceTypeCollectionGenerator</c>. To override, define a static method");
        bodySb.AppendLine($"        /// with this exact signature in the partial class — the generator will detect it and skip generation.</remarks>");
        bodySb.AppendLine("#if NETSTANDARD2_0");
        bodySb.AppendLine($"        public static ImmutableDictionary<Guid, {collection.InterfaceTypeName}> All()");
        bodySb.AppendLine("#else");
        bodySb.AppendLine($"        public static FrozenDictionary<Guid, {collection.InterfaceTypeName}> All()");
        bodySb.AppendLine("#endif");
        bodySb.AppendLine("        {");
        bodySb.AppendLine("            EnsureLookups();");
        bodySb.AppendLine("            return _all!;");
        bodySb.AppendLine("        }");
        bodySb.AppendLine();

        // ServiceCategory property (if specified)
        if (!string.IsNullOrEmpty(collection.ServiceCategory))
        {
            bodySb.AppendLine("        /// <summary>");
            bodySb.AppendLine("        /// The service category of this collection: its options read it as their category, and it is");
            bodySb.AppendLine("        /// recorded on the collection's TypeCollectionMetadata, which is written to types.TypeCollection.");
            bodySb.AppendLine("        /// </summary>");
            bodySb.AppendLine($"        public static string ServiceCategory => \"{collection.ServiceCategory}\";");
            bodySb.AppendLine();
        }

        // GetMetadata + FNV-1a hash emission (extracted to keep GenerateCode under the FDW006 line budget)
        AppendMetadataMethod(bodySb, collection);

        // Child collection accessors
        if (childCollections.Length > 0)
        {
            bodySb.AppendLine("        #region Child Collections");
            bodySb.AppendLine();

            // Generate typed accessor property for each child collection (returns Type for static access)
            foreach (var child in childCollections)
            {
                bodySb.AppendLine($"        /// <summary>");
                bodySb.AppendLine($"        /// Gets the {child.ChildName} child collection type.");
                bodySb.AppendLine($"        /// Use {child.ChildFullTypeName} directly for static member access.");
                bodySb.AppendLine($"        /// </summary>");
                bodySb.AppendLine($"        public static System.Type {child.ChildName} => typeof({child.ChildFullTypeName});");
                bodySb.AppendLine();
            }

            // Generate ChildCollections property returning all child types
            bodySb.AppendLine("        /// <summary>Gets all child collection types.</summary>");
            bodySb.AppendLine("        public static IReadOnlyCollection<System.Type> ChildCollectionTypes { get; } = new System.Type[]");
            bodySb.AppendLine("        {");
            foreach (var child in childCollections)
            {
                bodySb.AppendLine($"            typeof({child.ChildFullTypeName}),");
            }
            bodySb.AppendLine("        };");
            bodySb.AppendLine();

            bodySb.AppendLine("        #endregion");
            bodySb.AppendLine();
        }

        // NotFound sentinel - skip if a TypeOption named "NotFound" already exists
        if (CodeGeneration.GeneratesNotFound(options.Select(o => o.OptionName)))
        {
            bodySb.AppendLine($"        private static readonly {collection.InterfaceTypeName} _notFound = new NotFound{collection.ClassName}();");
            bodySb.AppendLine($"        /// <summary>Gets a sentinel instance returned when lookups fail.</summary>");
            bodySb.AppendLine($"        public static {collection.InterfaceTypeName} NotFound => _notFound;");
            bodySb.AppendLine();

            // NotFound sentinel class using shared generation (ServiceTypeCollectionModel implements required interface)
            CodeGeneration.GenerateNotFoundSentinelForServiceType(bodySb, collection, abstractMembers, collection.InterfaceTypeName, userDeclaredMembers);
        }

        bodySb.AppendLine("    }");
        bodySb.AppendLine("}");

        // Build final output: header + usings + body
        sb.AppendLine("// <auto-generated />");
        sb.AppendLine("#nullable enable");
        sb.AppendLine();

        // Write unconditional usings (sorted and deduped via HashSet)
        foreach (var ns in namespaces.OrderBy(n => n, StringComparer.Ordinal))
        {
            sb.AppendLine($"using {ns};");
        }

        // Write conditional usings for netstandard2.0 vs modern
        if (netstandardNamespaces.Count > 0 || modernNamespaces.Count > 0)
        {
            sb.AppendLine("#if NETSTANDARD2_0");
            foreach (var ns in netstandardNamespaces.OrderBy(n => n, StringComparer.Ordinal))
            {
                sb.AppendLine($"using {ns};");
            }
            sb.AppendLine("#else");
            foreach (var ns in modernNamespaces.OrderBy(n => n, StringComparer.Ordinal))
            {
                sb.AppendLine($"using {ns};");
            }
            sb.AppendLine("#endif");
        }

        sb.AppendLine();
        sb.Append(bodySb);

        return sb.ToString();
    }
    private static void AppendMetadataMethod(StringBuilder bodySb, ServiceTypeCollectionModel collection)
    {
        bodySb.AppendLine("        private static Fdw.Types.TypeCollectionMetadata? _metadata;");
        bodySb.AppendLine();
        bodySb.AppendLine("        /// <summary>Gets metadata describing this ServiceTypeCollection.</summary>");
        bodySb.AppendLine("        public static Fdw.Types.TypeCollectionMetadata GetMetadata()");
        bodySb.AppendLine("        {");
        bodySb.AppendLine("            EnsureLookups();");
        bodySb.AppendLine("            return _metadata ??= new Fdw.Types.TypeCollectionMetadata");
        bodySb.AppendLine("            {");
        bodySb.AppendLine($"                Id = ComputeFnv1aHash(\"{collection.FullName}\"),");
        bodySb.AppendLine($"                Name = \"{collection.ClassName}\",");
        bodySb.AppendLine($"                FullName = \"{collection.FullName}\",");

        // Map internal CollectionKind to Fdw.Types.CollectionKinds TypeCollection
        // ServiceType collections are always Service or MutableService
        // Pragma: source generators cannot use TypeCollections (bootstrapping problem)
#pragma warning disable FDW018
        var collectionKindValue = collection.Kind switch
        {
            CollectionKind.Immutable => "Fdw.Types.CollectionKinds.Service",
            CollectionKind.Mutable => "Fdw.Types.CollectionKinds.MutableService",
            _ => "Fdw.Types.CollectionKinds.Service"
        };
#pragma warning restore FDW018
        bodySb.AppendLine($"                CollectionKind = {collectionKindValue},");

        // ServiceCategory (if specified)
        if (!string.IsNullOrEmpty(collection.ServiceCategory))
        {
            bodySb.AppendLine($"                ServiceCategory = \"{collection.ServiceCategory}\",");
        }

        bodySb.AppendLine("                Options = _all!.Values.Select(o => new Fdw.Types.TypeOptionMetadata");
        bodySb.AppendLine("                {");
        bodySb.AppendLine("                    Id = ComputeFnv1aHash(o.Name),");
        bodySb.AppendLine("                    Name = o.Name,");
        bodySb.AppendLine($"                    TypeCollectionId = ComputeFnv1aHash(\"{collection.FullName}\"),");
        bodySb.AppendLine("                    FullTypeName = o.GetType().FullName ?? o.GetType().Name");
        bodySb.AppendLine("                }).ToList()");
        bodySb.AppendLine("            };");
        bodySb.AppendLine("        }");
        bodySb.AppendLine();

        // FNV-1a hash computation method
        bodySb.AppendLine("        /// <summary>Computes FNV-1a hash for string.</summary>");
        bodySb.AppendLine("        private static int ComputeFnv1aHash(string text)");
        bodySb.AppendLine("        {");
        bodySb.AppendLine("            unchecked");
        bodySb.AppendLine("            {");
        bodySb.AppendLine("                const int fnvOffsetBasis = unchecked((int)2166136261);");
        bodySb.AppendLine("                const int fnvPrime = 16777619;");
        bodySb.AppendLine("                int hash = fnvOffsetBasis;");
        bodySb.AppendLine("                foreach (char c in text)");
        bodySb.AppendLine("                {");
        bodySb.AppendLine("                    hash ^= c;");
        bodySb.AppendLine("                    hash *= fnvPrime;");
        bodySb.AppendLine("                }");
        bodySb.AppendLine("                return hash;");
        bodySb.AppendLine("            }");
        bodySb.AppendLine("        }");
        bodySb.AppendLine();
    }

    private static string? GetNamespaceFromFullTypeName(string fullTypeName)
    {
        if (string.IsNullOrEmpty(fullTypeName))
            return null;

        // Handle generic types - take the part before '<'
        var genericIndex = fullTypeName.IndexOf('<');
        var typeName = genericIndex > 0 ? fullTypeName.Substring(0, genericIndex) : fullTypeName;

        // Find the last dot to separate namespace from type name
        var lastDotIndex = typeName.LastIndexOf('.');
        if (lastDotIndex <= 0)
            return null;

        return typeName.Substring(0, lastDotIndex);
    }

    private static HashSet<string>? DetectUserDeclaredNotFoundMembers(Compilation compilation, ServiceTypeCollectionModel collection)
    {
        // Find the collection class type symbol
        var collectionSymbol = compilation.GetTypeByMetadataName($"{collection.Namespace}.{collection.ClassName}")
            ?? CodeGeneration.GetTypeByFullName(compilation, $"{collection.Namespace}.{collection.ClassName}");
        if (collectionSymbol is null) return null;

        // Look for a nested type named NotFound{ClassName}
        var sentinelName = $"NotFound{collection.ClassName}";
        var nestedType = collectionSymbol.GetTypeMembers(sentinelName).FirstOrDefault();
        if (nestedType is null) return null;

        // Collect declared member names (properties and methods)
        var members = new HashSet<string>(StringComparer.Ordinal);
        foreach (var member in nestedType.GetMembers())
        {
            if (member is IPropertySymbol prop && !prop.IsImplicitlyDeclared)
                members.Add(prop.Name);
            else if (member is IMethodSymbol method && method.MethodKind == MethodKind.Ordinary && !method.IsImplicitlyDeclared)
                members.Add(method.Name);
        }

        return members.Count > 0 ? members : null;
    }
}

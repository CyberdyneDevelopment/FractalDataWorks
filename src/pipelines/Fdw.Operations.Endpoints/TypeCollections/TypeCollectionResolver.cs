using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Abstractions.OptionTypes;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Operations.Endpoints.TypeCollections;

/// <summary>
/// Resolves TypeCollection types by name and retrieves their values using reflection.
/// </summary>
/// <remarks>
/// Why: TypeCollections (ConnectionTypes, MsSqlAuthenticationTypes, FilterOperators, etc.)
/// are concrete classes that live in many assemblies loaded by the entry-point host, not by
/// the endpoints assembly itself. The endpoints project does not (and must not) reference the
/// concrete connection/auth packages, so Type.GetType(name) cannot find them. The only viable
/// resolution is a bounded scan of the loaded assemblies for a public type whose simple name
/// matches and that exposes a static parameterless All() returning ITypeOption values. Results
/// are cached so the scan runs at most once per distinct collection name.
/// </remarks>
internal static class TypeCollectionResolver
{
    private static readonly ConcurrentDictionary<string, Type?> ResolvedCache =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Finds the CLR type for a TypeCollection by its simple name (case-insensitive).
    /// </summary>
    /// <param name="collectionName">The simple name of the TypeCollection (e.g., "ConnectionTypes").</param>
    /// <returns>The CLR type, or null if not found.</returns>
    /// <remarks>
    /// Why: scans the loaded assemblies for a public, non-generic class whose simple name matches
    /// the request and that carries a static parameterless All() method — the canonical
    /// TypeCollection accessor. Module initializers from Registration.SourceGenerators ensure the
    /// concrete option assemblies are loaded before any request reaches this endpoint.
    /// </remarks>
    public static Type? FindCollectionType(string collectionName)
    {
        if (string.IsNullOrWhiteSpace(collectionName))
            return null;

        return ResolvedCache.GetOrAdd(collectionName, ScanForCollectionType);
    }

    private static Type? ScanForCollectionType(string collectionName)
    {
        foreach (var type in LoadedClasses())
        {
            if (!string.Equals(type.Name, collectionName, StringComparison.OrdinalIgnoreCase))
                continue;

            if (HasAll(type))
                return type;
        }

        return null;
    }

    /// <summary>
    /// Lists every collection a loaded assembly declares, by class name, with its kind.
    /// </summary>
    /// <returns>The collections ordered by name; a name two assemblies share is listed once.</returns>
    /// <remarks>
    /// Why the collection attributes rather than "has a static All()": the by-name lookup above accepts any
    /// class with an All(), which is right for answering a request for one named type but would list every
    /// such class in the process. The attribute is what makes a class a collection.
    /// </remarks>
    public static IReadOnlyList<(string Name, string Kind, Type Type)> FindAll()
    {
        var found = new SortedDictionary<string, (string Kind, Type Type)>(StringComparer.OrdinalIgnoreCase);

        foreach (var type in LoadedClasses())
        {
            var kind = KindOf(type);
            if (kind is not null && HasAll(type))
                found.TryAdd(type.Name, (kind, type));
        }

        return found.Select(entry => (entry.Key, entry.Value.Kind, entry.Value.Type)).ToList();
    }

    private static readonly Dictionary<Type, string> KindByAttribute = new()
    {
        [typeof(TypeCollectionAttribute)] = "type",
        [typeof(MutableTypeCollectionAttribute)] = "type",
        [typeof(TypeInstanceCollectionAttribute)] = "type",
        [typeof(ServiceTypeCollectionAttribute)] = "service-type",
        [typeof(MutableServiceTypeCollectionAttribute)] = "service-type",
        [typeof(ServiceTypeInstanceCollectionAttribute)] = "service-type",
    };

    private static string? KindOf(Type type)
    {
        foreach (var attribute in type.GetCustomAttributes(inherit: false))
        {
            if (KindByAttribute.TryGetValue(attribute.GetType(), out var kind))
                return kind;
        }

        return null;
    }

    private static bool HasAll(Type type) =>
        type.GetMethod("All", BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null) is not null;

    private static IEnumerable<Type> LoadedClasses()
    {
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.IsDynamic)
                continue;

            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types.Where(t => t is not null).Cast<Type>().ToArray();
            }

            foreach (var type in types)
            {
                if (type.IsClass && !type.IsGenericTypeDefinition)
                    yield return type;
            }
        }
    }

    /// <summary>
    /// Gets all TypeOption values from a TypeCollection type using reflection.
    /// </summary>
    /// <param name="collectionType">The TypeCollection CLR type.</param>
    /// <returns>All TypeOption instances, or empty if the collection's All() method cannot be found.</returns>
    public static IReadOnlyList<ITypeOption> GetValues(Type collectionType)
    {
        var allMethod = collectionType.GetMethod("All", BindingFlags.Public | BindingFlags.Static);
        if (allMethod == null)
            return [];

        var result = allMethod.Invoke(null, null);
        if (result == null)
            return [];

        var values = new List<ITypeOption>();
        foreach (var item in (System.Collections.IEnumerable)result)
        {
            var candidate = UnwrapKeyValuePair(item);

            if (candidate is ITypeOption typeOption)
                values.Add(typeOption);
        }

        return values;
    }

    /// <summary>
    /// Returns the dictionary entry's value when <paramref name="item"/> is a
    /// <see cref="KeyValuePair{TKey, TValue}"/> (as yielded by a frozen-dictionary All()),
    /// otherwise returns the item unchanged.
    /// </summary>
    private static object? UnwrapKeyValuePair(object? item)
    {
        if (item == null)
            return null;

        var itemType = item.GetType();
        if (itemType.IsGenericType && itemType.GetGenericTypeDefinition() == typeof(KeyValuePair<,>))
            return itemType.GetProperty("Value")?.GetValue(item);

        return item;
    }

    /// <summary>
    /// Maps a TypeOption to a summary DTO, extracting ExpectedProperties and RequiredProperties
    /// via reflection when available.
    /// </summary>
    public static TypeCollectionValueSummaryDto ToSummary(ITypeOption typeOption)
    {
        return WithPipelineTypeShape(typeOption, WithWorkspaceJoinPolicyShape(typeOption, WithWorkspacePromotionShape(typeOption, WithWorkspaceNoteShape(typeOption, WithDataSetShapes(typeOption, new TypeCollectionValueSummaryDto
        {
            Id = IdOf(typeOption),
            Name = typeOption.Name,
            DisplayName = GetStringProperty(typeOption, "DisplayName"),
            Description = GetStringProperty(typeOption, "Description"),
            Category = string.IsNullOrEmpty(typeOption.Category) ? null : typeOption.Category,
            ExpectedProperties = GetStringListProperty(typeOption, "ExpectedProperties"),
            RequiredProperties = GetStringListProperty(typeOption, "RequiredProperties"),
            InheritableProperties = GetStringListProperty(typeOption, "InheritableProperties"),
            Parameters = TypeCollectionParameters.For(typeOption),
            Levels = typeOption is IWaitEvaluationMode mode ? mode.Levels : null,
            AcceptsRejectedRecords = typeOption is IAcceptsRejectedRecordsShape rejects ? rejects.AcceptsRejectedRecords : null,
            ReservedColumns = typeOption is IReservedColumnsShape reserved ? reserved.ReservedColumns : null,
            Inputs = typeOption is IFlowComponentShape component ? Nodes(WithCompletion(typeOption, component.Inputs, CompletionNodes.AfterInput)) : null,
            Outputs = typeOption is IFlowComponentShape shaped ? Nodes(WithCompletion(typeOption, shaped.Outputs, CompletionNodes.DoneOutput)) : null,
            Color = typeOption is IColorShape coloured ? coloured.Color : null,
            Rank = typeOption is IRankShape ranked ? ranked.Rank : null,
            NeedsAcknowledgement = typeOption is IAcknowledgementShape acknowledged ? acknowledged.NeedsAcknowledgement : null,
            IsAction = typeOption is IComponentType action ? action.IsAction : null,
            HoldsComponents = typeOption is IComponentType holder ? holder.HoldsComponents : null,
            IsDecision = typeOption is IComponentType kind ? kind is IDecisionComponentType : null,
            SummarySeparator = typeOption is IComponentType joined ? joined.SummarySeparator : null
        })))));
    }

    // The component types a graph pipeline type takes (FDW-10371), by the same rule its save applies; an option that is not a graph pipeline type takes none, so it stays null.
    private static TypeCollectionValueSummaryDto WithPipelineTypeShape(ITypeOption typeOption, TypeCollectionValueSummaryDto summary)
    {
        if (typeOption is IGraphPipelineType pipelineType)
            summary.AdmittedComponentTypes = [.. ComponentTypes.All().Where(pipelineType.Admits).Select(component => component.Name)];

        return summary;
    }

    // The two facts of a workspace note kind (FDW-9047); an option that is not a note kind states neither, so both stay null.
    private static TypeCollectionValueSummaryDto WithWorkspaceNoteShape(ITypeOption typeOption, TypeCollectionValueSummaryDto summary)
    {
        if (typeOption is IWorkspaceNoteKind note)
        {
            summary.CanBeAnswered = note.CanBeAnswered;
            summary.NeedsParent = note.NeedsParent;
        }

        return summary;
    }

    // The two facts of a workspace join policy (FDW-10585); an option of another collection has neither, so both stay null.
    private static TypeCollectionValueSummaryDto WithWorkspaceJoinPolicyShape(ITypeOption typeOption, TypeCollectionValueSummaryDto summary)
    {
        if (typeOption is IWorkspaceJoinPolicy policy)
        {
            summary.AutoApproves = policy.AutoApproves;
            summary.AcceptsRequests = policy.AcceptsRequests;
        }

        return summary;
    }

    // The facts a promotion reads (FDW-9069): of a workspace item
    // type, whether it can be promoted. An option of another collection states none, so all three stay null.
    private static TypeCollectionValueSummaryDto WithWorkspacePromotionShape(ITypeOption typeOption, TypeCollectionValueSummaryDto summary)
    {
        if (typeOption is IWorkspaceItemType resourceKind)
            summary.CanBePromoted = resourceKind.CanBePromoted;

        return summary;
    }

    // The facts of the data set shapes (FDW-8068), set here because the initializer above is at the complexity FDW007 allows.
    private static TypeCollectionValueSummaryDto WithDataSetShapes(ITypeOption typeOption, TypeCollectionValueSummaryDto summary)
    {
        if (typeOption is IDataSetCompositionShape composition)
        {
            summary.AllowsMultipleSources = composition.AllowsMultipleSources;
            summary.RequiresJoins = composition.RequiresJoins;
        }

        if (typeOption is IJoinShape join)
        {
            summary.RequiresConditions = join.RequiresConditions;
            summary.JoinsSources = join.JoinsSources;
        }

        if (typeOption is IDataSetKeyShape key)
            summary.AllowsDataSetKey = key.AllowsDataSetKey;

        return summary;
    }

    // Every component kind has the completion nodes besides the row nodes it declares (FDW-3640); another shape that lists nodes does not.
    private static IReadOnlyList<FlowNodeSpec> WithCompletion(ITypeOption typeOption, IReadOnlyList<FlowNodeSpec> nodes, FlowNodeSpec completion) =>
        typeOption is IComponentType ? [.. nodes, completion] : nodes;

    private static List<TypeCollectionValueNodeDto> Nodes(IReadOnlyList<FlowNodeSpec> nodes) =>
        nodes.Select(node => new TypeCollectionValueNodeDto
        {
            Name = node.Name,
            IsNamedByUser = node.IsNamedByUser,
            Min = node.Min,
            Max = node.Max,
            IsError = node.IsError,
            HelpText = node.HelpText,
            NamedBySetting = node.NamedBySetting,
            IsCompletion = node.IsCompletion
        }).ToList();

    /// <summary>
    /// Reads a type option's Id via reflection.
    /// </summary>
    /// <remarks>
    /// A non-generic <see cref="ITypeOption"/> carries no Id: the Id's type is its collection's key type,
    /// declared once on <c>ITypeOption&lt;TKey&gt;</c>. This summary spans collections of every key type,
    /// so it reads the property the way it reads the others here.
    /// </remarks>
    private static object? IdOf(ITypeOption typeOption)
        => typeOption.GetType().GetProperty("Id")?.GetValue(typeOption);

    /// <summary>
    /// Reads a string property from an object via reflection.
    /// Returns null when the property does not exist or holds no text, so the caller reports absence
    /// as absence rather than as an invented label.
    /// </summary>
    private static string? GetStringProperty(object obj, string propertyName)
    {
        var text = obj.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance)?.GetValue(obj) as string;
        return string.IsNullOrEmpty(text) ? null : text;
    }

    /// <summary>
    /// Extracts a string list property from an object via reflection.
    /// Returns an empty list if the property does not exist or is not a string collection.
    /// </summary>
    private static IReadOnlyList<string> GetStringListProperty(object obj, string propertyName)
    {
        var propInfo = obj.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
        if (propInfo == null)
            return [];

        var value = propInfo.GetValue(obj);
        if (value is IReadOnlyList<string> readOnlyList)
            return readOnlyList;

        if (value is IEnumerable<string> enumerable)
            return enumerable.ToList();

        return [];
    }
}

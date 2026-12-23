using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.RowQuery;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections;

/// <summary>
/// Refuses a command whose filter compares a field that keeps a time zone offset with a date that has none, or the other way round (FDW-10370).
/// </summary>
/// <remarks>
/// A store given such a pair fills in a time zone of its own. The field's type decides, so no row is read. A condition is not checked when the
/// type of its field is not known here: a field typed object with no portable type, or a container the command's stores do not hold once.
/// </remarks>
public static class StoredFilterOffsets
{
    // One value of each kind of date field; only whether it carries an offset is read.
    private static readonly Dictionary<Type, object> Samples = new()
    {
        [typeof(DateTimeOffset)] = DateTimeOffset.UnixEpoch,
        [typeof(DateTime)] = DateTime.MinValue,
        [typeof(DateOnly)] = DateOnly.MinValue,
    };

    /// <summary>Checks a filter that reaches a store outside a command's own filter, such as the source filter of a set-based load.</summary>
    /// <param name="filter">The filter, or null for none.</param>
    /// <param name="container">The container the filter restricts.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>Success; or the refusal, with the field and the operator.</returns>
    public static IGenericResult Check(IFilterExpression? filter, IStorageContainer container, ILogger logger) =>
        Refusal(filter?.Root, null, container, logger) is { } refused ? refused : GenericResult.Success();

    /// <summary>The refusal of the first condition of a command's filter that mixes the two, or null.</summary>
    /// <param name="command">The command; one of a kind that has no filter is not refused.</param>
    /// <param name="container">The container the command runs against.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The failure, or null.</returns>
    internal static IGenericResult? Refusal(IGenericCommand command, IStorageContainer container, ILogger logger) =>
        command is IQueryCommand query
            ? Refusal(query.Filter?.Root, query, container, logger)
            : Refusal((command as IFilterableCommand)?.Filter?.Root, null, container, logger);

    private static IGenericResult? Refusal(IFilterNode? root, IQueryCommand? query, IStorageContainer container, ILogger logger)
    {
        if (root is null)
            return null;

        foreach (var read in FilterNodeKinds.Reads(root))
        {
            if (FieldType(query, container, read) is { } type
                && Samples.TryGetValue(type, out var sample)
                && FilterOffsets.Check(read.Condition, sample, logger) is { IsFailure: true } refused)
            {
                return refused;
            }
        }

        return null;
    }

    // The one type of the field a condition tests, or null when it is not known. A column is written with its container, or bare: a bare one is a column of
    // the related rows the condition is in, or else of the command's own container.
    private static Type? FieldType(IQueryCommand? query, IStorageContainer container, FilterConditionRead read)
    {
        var (qualifier, column) = QualifiedColumn.Split(read.Condition.PropertyName);
        if (qualifier is not null)
            return TypeIn(Containers(query, container, qualifier), column);
        if (read.Container is not null)
            return TypeIn(Containers(query, container, read.Container), column);

        // A query that stacks containers filters the stacked rows, by the aliases its projection gives.
        return query is { Unions.Count: > 0 }
            ? query.Projection?.Fields.FirstOrDefault(field => string.Equals(field.Alias, column, StringComparison.Ordinal)) is { } stacked
                ? TypeIn([container], stacked.PropertyName)
                : null
            : TypeIn([container], column);
    }

    private static Type? TypeIn(IEnumerable<IStorageContainer> containers, string column)
    {
        var types = containers
            .SelectMany(held => held.Schema.Fields)
            .Where(field => string.Equals(field.Name, column, StringComparison.OrdinalIgnoreCase))
            .Select(TypeOf)
            .Distinct()
            .ToList();
        return types.Count == 1 ? types[0] : null;
    }

    private static IEnumerable<IStorageContainer> Containers(IQueryCommand? query, IStorageContainer container, string name)
    {
        if (string.Equals(name, container.Name, StringComparison.Ordinal))
            return [container];
        if (container is not IDataContainer anchor)
            return [];

        var pathName = query?.Joins.FirstOrDefault(join => string.Equals(join.TargetContainerName, name, StringComparison.Ordinal))?.TargetPathName;
        IEnumerable<IDataStore> stores = anchor.Parent.Store is ISiblingDataStores connected
            ? connected.Siblings.Prepend(anchor.Parent.Store)
            : [anchor.Parent.Store];
        return stores
            .SelectMany(store => store.Paths)
            .Where(path => pathName is null || string.Equals(path.Name, pathName, StringComparison.Ordinal))
            .SelectMany(path => path.Containers)
            .Where(held => string.Equals(held.Name, name, StringComparison.Ordinal));
    }

    // A field its connection kind does not type is typed object and carries the portable type of its store type.
    private static Type TypeOf(IField field) =>
        field.FieldType.ClrType == typeof(object) && field.ExplicitType is { } portable
            ? portable.ClrType
            : field.FieldType.ClrType.WithoutNullable();
}

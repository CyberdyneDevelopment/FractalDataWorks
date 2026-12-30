using System;
using System.Collections.Generic;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Logging;
using Fdw.Services.Connections.RowQuery.FilterNodes;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.RowQuery;

/// <summary>
/// Validates that every column a filter condition or join condition references is a DECLARED field on
/// the relevant container's schema — the container's <see cref="IDataNode.Nodes"/> field children
/// ARE the schema, and a filter/join referencing an undeclared column is a schema/configuration error,
/// not a "no match" data condition.
/// </summary>
/// <remarks>
/// Why this exists: without this check, a filter or join column absent from the target container's
/// declared schema (a typo, or a schema/query mismatch) resolves to <see langword="null"/> when read
/// from a row and is silently treated as "no match" by <see cref="RecordRowMatcher"/> — the read then
/// returns zero rows and still reports SUCCESS. Combined with <see cref="RecordRowValidator"/> (which
/// guarantees every DECLARED non-nullable field is actually present on every row), this closes the gap:
/// a column that is genuinely part of the schema and required is guaranteed present; a column that is
/// NOT part of the schema at all is now a fail-loud configuration error instead of a silent empty match.
/// </remarks>
public static class RecordColumnValidator
{
    /// <summary>
    /// Validates the join's field pair: the child-side field must be declared on
    /// <paramref name="primaryContainer"/>; the parent-side field must be declared on
    /// <paramref name="joinedContainer"/>.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    [ReturnsResultCodes(21016)]
    public static Result ValidateJoinColumns<TOwner>(
        string leftField,
        string rightField,
        IDataContainer primaryContainer,
        IDataContainer joinedContainer,
        ILogger<TOwner> logger)
    {
        if (!ContainerFields.Declares(primaryContainer, leftField))
            return Failure.From(RecordQueryLog<TOwner>.JoinColumnNotDeclared(logger, leftField, primaryContainer.Name));

        if (!ContainerFields.Declares(joinedContainer, rightField))
            return Failure.From(RecordQueryLog<TOwner>.JoinColumnNotDeclared(logger, rightField, joinedContainer.Name));

        return Result.Succeeded();
    }

    /// <summary>
    /// Walks the (already grammar-validated — see <see cref="RecordQueryValidator"/>) filter tree and
    /// validates every referenced column against the relevant container's declared fields: a bare column
    /// against <paramref name="primaryContainer"/>, a <c>"{parentContainerName}.Column"</c>-qualified
    /// one against <paramref name="joinedContainer"/>.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result ValidateFilterColumns<TOwner>(
        IFilterNode? node,
        IDataContainer primaryContainer,
        IDataContainer? joinedContainer,
        string? parentContainerName,
        ILogger<TOwner> logger)
    {
        var joined = new Dictionary<string, IDataContainer>(StringComparer.Ordinal);
        if (joinedContainer is not null && parentContainerName is not null)
            joined[parentContainerName] = joinedContainer;
        return ValidateFilterColumns(node, primaryContainer, joined, logger);
    }

    /// <summary>
    /// Validates every referenced column against the relevant container's declared fields: a bare
    /// column against <paramref name="primaryContainer"/>, a <c>"{container}.Column"</c>-qualified one
    /// against the joined container of that name.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result ValidateFilterColumns<TOwner>(
        IFilterNode? node,
        IDataContainer primaryContainer,
        IReadOnlyDictionary<string, IDataContainer> joinedContainers,
        ILogger<TOwner> logger)
    {
        if (node is null)
            return Result.Succeeded();

        var handler = RowQueryNodes.HandlerFor(node);
        return ReferenceEquals(handler, RowQueryNodeHandlers.NotFound)
            ? RecordQueryValidator.UnsupportedNode(node, logger)
            : handler.ValidateColumns(node, primaryContainer, joinedContainers, logger);
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(90000, 99999)]
    internal static Result ValidateGroupColumns<TOwner>(
        FilterGroup group,
        IDataContainer primaryContainer,
        IReadOnlyDictionary<string, IDataContainer> joinedContainers,
        ILogger<TOwner> logger)
    {
        foreach (var child in group.Nodes)
        {
            var childResult = ValidateFilterColumns(child, primaryContainer, joinedContainers, logger);
            if (!childResult.IsSuccess)
                return childResult;
        }

        return Result.Succeeded();
    }

    [ReturnsResultCodes(21015, 21018)]
    internal static Result ValidateCondition<TOwner>(
        FilterCondition condition,
        IDataContainer primaryContainer,
        IReadOnlyDictionary<string, IDataContainer> joinedContainers,
        ILogger<TOwner> logger)
    {
        var (qualifier, column) = QualifiedColumn.Split(condition.PropertyName);

        if (qualifier is null)
        {
            return ContainerFields.Declares(primaryContainer, column)
                ? Result.Succeeded()
                : Failure.From(RecordQueryLog<TOwner>.FilterColumnNotDeclared(logger, column, primaryContainer.Name));
        }

        // A condition may qualify with the queried container's own name. SQL accepts that form, so
        // a caller that writes it is not making a mistake.
        if (string.Equals(qualifier, primaryContainer.Name, StringComparison.Ordinal))
        {
            return ContainerFields.Declares(primaryContainer, column)
                ? Result.Succeeded()
                : Failure.From(RecordQueryLog<TOwner>.FilterColumnNotDeclared(logger, column, primaryContainer.Name));
        }

        if (joinedContainers.TryGetValue(qualifier, out var joinedContainer))
        {
            return ContainerFields.Declares(joinedContainer, column)
                ? Result.Succeeded()
                : Failure.From(RecordQueryLog<TOwner>.FilterColumnNotDeclared(logger, column, joinedContainer.Name));
        }

        return Failure.From(RecordQueryLog<TOwner>.UnknownFilterQualifier(logger, qualifier, condition.PropertyName));
    }
}

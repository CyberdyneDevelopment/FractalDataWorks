using System;
using System.Collections.Generic;
using System.Globalization;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Services.Connections.RowQuery.DateValues;
using Fdw.Services.Connections.RowQuery.FilterNodes;

namespace Fdw.Services.Connections.RowQuery;

/// <summary>
/// Evaluates the (grammar-validated — see <see cref="RecordQueryValidator"/>) AND-of-equality
/// predicate tree of a <c>QueryCommand</c> against in-memory row dictionaries, against the rows its
/// INNER joins pair (child row → same-path parent rows) with real INNER JOIN semantics: ALL
/// matching parent rows are considered, and the child row survives if ANY pairing satisfies the
/// parent-qualified filter.
/// </summary>
/// <remarks>
/// Format-agnostic, transport-agnostic: operates purely on <see cref="IReadOnlyDictionary{TKey,TValue}"/>
/// rows (the shape every <c>IRowSourceReader</c>/<c>DataRecord.ToDictionary()</c> decode produces) — it
/// never touches a file, a socket, or a specific serialization format. Any record-connector-based
/// connection (FileSystem today, Http later) can reuse it once it has decoded rows in this shape.
/// </remarks>
public static class RecordRowMatcher
{
    /// <summary>
    /// Determines whether <paramref name="childRow"/> survives an INNER JOIN against
    /// <paramref name="parentRows"/> on <paramref name="leftField"/> = <paramref name="rightField"/>
    /// AND satisfies <paramref name="filter"/> for at least one matching parent pairing.
    /// </summary>
    /// <remarks>
    /// Why this is real INNER JOIN semantics, not first-match-only: files carry no PK enforcement, so
    /// two parent rows can legitimately share a join-key value. SQL's INNER JOIN produces a row for
    /// EVERY matching pairing and keeps the child if any pairing satisfies the WHERE clause; resolving
    /// only the FIRST matching parent silently drops a child row a real INNER JOIN would have kept
    /// (NO FALLBACKS — this is a correctness gap, not a convenience shortcut).
    /// <para>
    /// How the two join keys compare as text is the caller's to state (FDW-8053): this matcher reads no setting, and a caller that wants the
    /// server's choice asks <c>IInMemoryJoinPolicy</c>. The filter ignores case whatever the caller states for the keys.
    /// </para>
    /// </remarks>
    public static bool MatchesJoinedRow(
        IReadOnlyDictionary<string, object?> childRow,
        IReadOnlyList<IReadOnlyDictionary<string, object?>> parentRows,
        string leftField,
        string rightField,
        string parentContainerName,
        IFilterNode? filter,
        StringComparison keyText,
        string? primaryContainerName = null)
    {
        if (!childRow.TryGetValue(leftField, out var leftValue) || leftValue is null)
            return false;

        for (var i = 0; i < parentRows.Count; i++)
        {
            var parentRow = parentRows[i];
            if (!parentRow.TryGetValue(rightField, out var rightValue) || !ValuesEqual(leftValue, rightValue, keyText))
                continue;

            if (Matches(childRow, parentRow, parentContainerName, filter, primaryContainerName))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Evaluates <paramref name="node"/> (a <see cref="FilterCondition"/> leaf or a
    /// <see cref="FilterGroup"/> composite) against <paramref name="childRow"/> and the optional
    /// joined <paramref name="parentRow"/>. A bare column name resolves against the child row; a
    /// dotted <c>"{parentContainerName}.Col"</c> qualifier resolves against the parent row, and a
    /// <c>"{primaryContainerName}.Col"</c> qualifier resolves against the child row — the form SQL
    /// accepts for the queried container itself.
    /// </summary>
    public static bool Matches(
        IReadOnlyDictionary<string, object?> childRow,
        IReadOnlyDictionary<string, object?>? parentRow,
        string? parentContainerName,
        IFilterNode? node,
        string? primaryContainerName = null)
        => Matches(childRow, JoinedRowsOf(parentRow, parentContainerName), node, primaryContainerName);

    /// <summary>
    /// Evaluates <paramref name="node"/> against <paramref name="childRow"/> and the rows every join
    /// brought in, keyed by the container each came from. A bare column resolves against the child
    /// row; a <c>"{container}.Col"</c> qualifier resolves against that container's joined row, and a
    /// <c>"{primaryContainerName}.Col"</c> qualifier against the child row.
    /// </summary>
    public static bool Matches(
        IReadOnlyDictionary<string, object?> childRow,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> joinedRows,
        IFilterNode? node,
        string? primaryContainerName)
    {
        if (node is null)
            return true;

        var handler = RowQueryNodes.HandlerFor(node);
        return ReferenceEquals(handler, RowQueryNodeHandlers.NotFound)
            ? throw new InvalidOperationException(
                $"Unsupported filter node type '{node.GetType().Name}' reached the matcher — RecordQueryValidator should have rejected it first.")
            : handler.Matches(node, childRow, joinedRows, primaryContainerName);
    }

    private static Dictionary<string, IReadOnlyDictionary<string, object?>> JoinedRowsOf(
        IReadOnlyDictionary<string, object?>? parentRow, string? parentContainerName)
    {
        var joined = new Dictionary<string, IReadOnlyDictionary<string, object?>>(StringComparer.Ordinal);
        if (parentRow is not null && parentContainerName is not null)
            joined[parentContainerName] = parentRow;
        return joined;
    }

    internal static bool EvaluateGroup(
        IReadOnlyDictionary<string, object?> childRow,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> joinedRows,
        FilterGroup group,
        string? primaryContainerName)
    {
        if (ReferenceEquals(group.Operator, LogicalOperator.Or))
        {
            foreach (var child in group.Nodes)
            {
                if (Matches(childRow, joinedRows, child, primaryContainerName))
                    return true;
            }
            return false;
        }

        foreach (var child in group.Nodes)
        {
            if (!Matches(childRow, joinedRows, child, primaryContainerName))
                return false;
        }
        return true;
    }

    internal static bool EvaluateCondition(
        IReadOnlyDictionary<string, object?> childRow,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> joinedRows,
        FilterCondition condition,
        string? primaryContainerName)
    {
        var (row, columnName) = ResolveTarget(childRow, joinedRows, condition.PropertyName, primaryContainerName);
        if (row is null)
            return false;

        row.TryGetValue(columnName, out var actual);

        return condition.Operator switch
        {
            EqualOperator => ValuesEqual(actual, condition.Value, StringComparison.OrdinalIgnoreCase),
            NotEqualOperator => !ValuesEqual(actual, condition.Value, StringComparison.OrdinalIgnoreCase),
            FilterOperatorBase op => op.Matches(actual, condition.Value),
            _ => ValuesEqual(actual, condition.Value, StringComparison.OrdinalIgnoreCase),
        };
    }

    private static (IReadOnlyDictionary<string, object?>? Row, string Column) ResolveTarget(
        IReadOnlyDictionary<string, object?> childRow,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, object?>> joinedRows,
        string propertyName,
        string? primaryContainerName)
    {
        var (qualifier, column) = QualifiedColumn.Split(propertyName);
        if (qualifier is null)
            return (childRow, column);

        // The queried container may be named explicitly, as it may in SQL.
        if (primaryContainerName is not null && string.Equals(qualifier, primaryContainerName, StringComparison.Ordinal))
            return (childRow, column);

        return joinedRows.TryGetValue(qualifier, out var joined) ? (joined, column) : (null, column);
    }

    // The equality of two values, text compared as stated: a filter ignores case, an evaluator's join states the server's choice, and
    // MatchesJoinedRow states its caller's (FDW-8053).
    internal static bool ValuesEqual(object? left, object? right, StringComparison text)
    {
        if (left is null || right is null)
            return false;

        if (TryCompareGuid(left, right, out var guidEqual))
            return guidEqual;

        if (TryCompareBoolean(left, right, out var boolEqual))
            return boolEqual;

        if (TryCompareNumeric(left, right, out var numericEqual))
            return numericEqual;

        if (TryCompareString(left, right, text, out var stringEqual))
            return stringEqual;

        if (TryCompareDateTime(left, right, out var dateEqual))
            return dateEqual;

        throw new InvalidOperationException(
            $"Unsupported comparison value type '{left.GetType().Name}'/'{right.GetType().Name}' — only string, bool, Guid, numeric, DateTime and DateTimeOffset values can be compared.");
    }

    private static bool TryCompareGuid(object left, object right, out bool equal)
    {
        if (left is not Guid && right is not Guid)
        {
            equal = false;
            return false;
        }

        var leftGuid = ToGuid(left);
        var rightGuid = ToGuid(right);
        equal = leftGuid.HasValue && rightGuid.HasValue && leftGuid.Value == rightGuid.Value;
        return true;
    }

    private static bool TryCompareBoolean(object left, object right, out bool equal)
    {
        if (left is not bool && right is not bool)
        {
            equal = false;
            return false;
        }

        equal = ToBoolean(left) == ToBoolean(right);
        return true;
    }

    private static bool TryCompareNumeric(object left, object right, out bool equal)
    {
        if (!NumberValues.IsNumber(left) || !NumberValues.IsNumber(right))
        {
            equal = false;
            return false;
        }

        equal = Convert.ToDecimal(left, CultureInfo.InvariantCulture) == Convert.ToDecimal(right, CultureInfo.InvariantCulture);
        return true;
    }

    private static bool TryCompareString(object left, object right, StringComparison comparison, out bool equal)
    {
        if (left is not string && right is not string)
        {
            equal = false;
            return false;
        }

        equal = string.Equals(
            Convert.ToString(left, CultureInfo.InvariantCulture),
            Convert.ToString(right, CultureInfo.InvariantCulture),
            comparison);
        return true;
    }

    private static bool TryCompareDateTime(object left, object right, out bool equal)
    {
        var leftIsDate = left is DateTime or DateTimeOffset;
        var rightIsDate = right is DateTime or DateTimeOffset;
        if (!leftIsDate || !rightIsDate)
        {
            equal = false;
            return false;
        }

        equal = ToDateTimeOffset(left) == ToDateTimeOffset(right);
        return true;
    }

    private static Guid? ToGuid(object value) => value switch
    {
        Guid guid => guid,
        string text when Guid.TryParse(text, out var parsed) => parsed,
        _ => null,
    };

    private static bool ToBoolean(object value) => value switch
    {
        bool flag => flag,
        string text when bool.TryParse(text, out var parsedBool) => parsedBool,
        string text when int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedInt) => parsedInt != 0,
        long integral => integral != 0,
        int integer => integer != 0,
        decimal number => number != 0,
        double real => real != 0,
        _ => Convert.ToBoolean(value, CultureInfo.InvariantCulture),
    };

    private static DateTimeOffset ToDateTimeOffset(object value)
    {
        var reader = DateValueReaders.ByName(value.GetType().Name);
        return ReferenceEquals(reader, DateValueReaders.NotFound)
            ? throw new InvalidOperationException($"Unsupported date/time value type '{value.GetType().Name}'.")
            : reader.Read(value);
    }
}

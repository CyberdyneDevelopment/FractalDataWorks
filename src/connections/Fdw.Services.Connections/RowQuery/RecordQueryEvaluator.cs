using System;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Connections.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.RowQuery;

/// <summary>
/// Orchestrates the shared, format-agnostic record-query pipeline: validate the command's filter/join
/// shape (<see cref="RecordQueryValidator"/>), validate every decoded row against its container's
/// DECLARED field schema (<see cref="RecordRowValidator"/>), validate every filter/join column against
/// the relevant container's declared fields (<see cref="RecordColumnValidator"/>), resolve each INNER
/// JOIN's rows via the caller-supplied <see cref="JoinedRowsLoader"/>, then
/// filter/join-match every primary row with real INNER JOIN semantics (<see cref="RecordRowMatcher"/>).
/// Materialization to a POCO type is a separate step (<see cref="RecordRowMaterializer"/>) — this type
/// only produces the matched row set.
/// </summary>
public static class RecordQueryEvaluator
{
    /// <summary>
    /// Applies <paramref name="filter"/>/<paramref name="joins"/> over <paramref name="rows"/>,
    /// resolving each join's rows via <paramref name="loadJoinedRows"/> when
    /// present. Fails loud (structured MessageLogging) when: the filter/join shape is unsupported; a
    /// row (primary or joined) is missing a value for a field its container declares non-nullable; a
    /// filter/join column is not declared on its target container; the joined rows cannot be loaded; or a
    /// filter condition or join key compares a date that carries a time zone offset with one that carries none.
    /// Never a silent partial/empty match.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A join's text keys that differ only in case match as <paramref name="joinPolicy"/> says (FDW-8053). The policy is asked only when two key
    /// texts of one condition differ in case alone. Where none do, both answers keep the same rows and nothing is read; this is what lets a
    /// settings read that joins its own rows by key, as one over configuration kept in files does, run without asking the policy that is reading it.
    /// </para>
    /// <para>
    /// So a policy that cannot answer (the setting cannot be read) fails a query whose joins hold such a pair, and does not fail one whose joins
    /// hold none. No case rule is assumed for the first.
    /// </para>
    /// <para>
    /// A connection built before any policy is registered passes none: a host reads its server configuration through such a connection while it
    /// starts. A query whose joins hold such a pair is then refused; every other query runs.
    /// </para>
    /// </remarks>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="rows">The primary container's decoded rows.</param>
    /// <param name="primaryContainer">The primary container — the source of its declared field schema.</param>
    /// <param name="filter">The command's filter expression, if any.</param>
    /// <param name="joins">The command's join expressions: INNER joins, each on one or more conditions that must all hold.</param>
    /// <param name="loadJoinedRows">Loads the join target's container and rows.</param>
    /// <param name="joinPolicy">Says whether a join's text key that differs only in case matches: the server's choice (FDW-8053). It is asked only when two key texts differ in case alone; a failure to answer, or no policy at all, then fails the query. Filters always ignore case.</param>
    /// <param name="logger">Logger for the structured evaluation trace/failure.</param>
    /// <param name="cancellationToken">Cancellation token for the join-rows load.</param>
    /// <param name="ordering">The command's ordering, if any. Applied here because a file cannot.</param>
    /// <param name="paging">The command's page, if any. Applied after ordering, as SQL would.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>>> Evaluate<TOwner>(
        IReadOnlyList<IReadOnlyDictionary<string, object?>> rows,
        IDataContainer primaryContainer,
        IFilterExpression? filter,
        IReadOnlyList<IJoinExpression> joins,
        JoinedRowsLoader loadJoinedRows,
        IInMemoryJoinPolicy? joinPolicy,
        ILogger<TOwner> logger,
        IOrderingExpression? ordering = null,
        IPagingExpression? paging = null,
        CancellationToken cancellationToken = default)
    {
        RecordQueryLog<TOwner>.EvaluatingQuery(logger, rows.Count, filter?.Root is not null, joins.Count);

        var shapeResult = RecordQueryValidator.ValidateShape(filter?.Root, joins, logger);
        if (!shapeResult.IsSuccess)
            return shapeResult.PassUp<IReadOnlyList<IReadOnlyDictionary<string, object?>>>();

        var primaryRowsValid = RecordRowValidator.Validate(rows, primaryContainer, logger);
        if (!primaryRowsValid.IsSuccess)
            return primaryRowsValid.PassUp<IReadOnlyList<IReadOnlyDictionary<string, object?>>>();

        var joinResult = await ResolveJoins(joins, primaryContainer, loadJoinedRows, logger, cancellationToken).ConfigureAwait(false);
        if (!joinResult.HasSucceeded(out var joinResultValue))
            return joinResult.PassUp<IReadOnlyList<IReadOnlyDictionary<string, object?>>>();

        var resolved = joinResultValue!;
        var joinedContainers = new Dictionary<string, IDataContainer>(StringComparer.Ordinal);
        foreach (var join in resolved)
            joinedContainers[join.ParentContainerName] = join.Container;

        var filterColumnsValid = RecordColumnValidator.ValidateFilterColumns(
            filter?.Root, primaryContainer, joinedContainers, logger);
        if (!filterColumnsValid.IsSuccess)
            return filterColumnsValid.PassUp<IReadOnlyList<IReadOnlyDictionary<string, object?>>>();

        var joinText = await JoinText(rows, resolved, joinPolicy, primaryContainer.Name, logger, cancellationToken).ConfigureAwait(false);
        if (!joinText.HasSucceeded(out var joinTextValue))
            return joinText.PassUp<IReadOnlyList<IReadOnlyDictionary<string, object?>>>();

        var offsetsValid = ValidateOffsets(rows, resolved, filter, primaryContainer.Name, logger);
        if (!offsetsValid.IsSuccess)
            return offsetsValid.PassUp<IReadOnlyList<IReadOnlyDictionary<string, object?>>>();

        var matched = MatchRows(rows, resolved, filter, primaryContainer.Name, joinTextValue);

        var ordered = ApplyOrdering(matched, ordering);
        var paged = ApplyPaging(ordered, paging);

        RecordQueryLog<TOwner>.QueryEvaluated(logger, paged.Count, rows.Count);
        return Result<IReadOnlyList<IReadOnlyDictionary<string, object?>>>.Succeeded(paged);
    }

    [ReturnsResultCodes(21014, 21016, 21021, 91010)]
    [ReturnsCodesOfArgument(nameof(loadJoinedRows))]
    private static async Task<Result<List<JoinResolution>>> ResolveJoins<TOwner>(
        IReadOnlyList<IJoinExpression> joins,
        IDataContainer primaryContainer,
        JoinedRowsLoader loadJoinedRows,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken)
    {
        var resolved = new List<JoinResolution>(joins.Count);
        foreach (var join in joins)
        {
            // The loader reads the join target by name in the path it reads, which is the queried container's; a join that states another path is refused, never read from this one (FDW-8945).
            if (join.TargetPathName is { } pathName && !string.Equals(pathName, primaryContainer.Parent.Name, StringComparison.Ordinal))
                return Failure.From(RecordQueryLog<TOwner>.JoinTargetPathNotRead(logger, join.TargetContainerName, pathName, primaryContainer.Parent.Name));

            var joinedResult = await loadJoinedRows(join.TargetContainerName, cancellationToken).ConfigureAwait(false);
            if (!joinedResult.HasSucceeded(out var joined))
                return joinedResult.PassUp<List<JoinResolution>>();

            var joinedContainer = joined!.Container;
            var parentRows = joined!.Rows;
            RecordQueryLog<TOwner>.JoinTargetResolved(logger, joinedContainer.Name, parentRows.Count);

            var joinedRowsValid = RecordRowValidator.Validate(parentRows, joinedContainer, logger);
            if (!joinedRowsValid.IsSuccess)
                return joinedRowsValid.PassUp<List<JoinResolution>>();

            // The left column belongs to the container the join starts from: the queried container,
            // or an earlier join's target (RecordQueryValidator has checked it is one of those).
            var sourceContainer = primaryContainer;
            if (join.SourceContainerName is { } source)
                sourceContainer = resolved.First(r => string.Equals(r.ParentContainerName, source, StringComparison.Ordinal)).Container;

            var joinColumnsValid = ValidateConditions(join, sourceContainer, joinedContainer, logger);
            if (!joinColumnsValid.IsSuccess)
                return joinColumnsValid.PassUp<List<JoinResolution>>();

            resolved.Add(new JoinResolution(joinedContainer, parentRows, join.JoinConditions, join.TargetContainerName, join.SourceContainerName));
        }

        return Result<List<JoinResolution>>.Succeeded(resolved);
    }

    // Every condition's two columns are declared, each on its own side's container.
    [ReturnsResultCodes(21016)]
    private static Result ValidateConditions<TOwner>(IJoinExpression join, IDataContainer sourceContainer, IDataContainer joinedContainer, ILogger<TOwner> logger)
    {
        foreach (var (leftField, rightField) in join.JoinConditions)
        {
            if (join.SourceContainerName is { } source)
                RecordQueryLog<TOwner>.JoinContinuesFrom(logger, join.TargetContainerName, source, leftField, rightField);

            var declared = RecordColumnValidator.ValidateJoinColumns(leftField, rightField, sourceContainer, joinedContainer, logger);
            if (!declared.IsSuccess)
                return declared;
        }

        return Result.Succeeded();
    }

    // No filter condition and no join key compares a date with a time zone offset and one without (FDW-10361).
    [ReturnsResultCodes(21005)]
    private static Result ValidateOffsets(
        IReadOnlyList<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyList<JoinResolution> joins,
        IFilterExpression? filter,
        string primaryContainerName,
        ILogger logger)
    {
        foreach (var join in joins)
        {
            var keysValid = RecordOffsetValidator.ValidateJoin(join.Conditions, SourceRows(rows, joins, join), join.Rows, logger);
            if (!keysValid.IsSuccess)
                return keysValid;
        }

        return RecordOffsetValidator.ValidateFilter(
            filter?.Root,
            qualifier => qualifier is null || string.Equals(qualifier, primaryContainerName, StringComparison.Ordinal)
                ? rows
                : joins.Where(join => string.Equals(join.ParentContainerName, qualifier, StringComparison.Ordinal)).SelectMany(join => join.Rows),
            logger);
    }

    // How the joins compare text. The server is asked only where its answer changes the result: two key texts of one condition that differ in
    // case alone. Where no two do, both rules keep the same rows and nothing is read, so a configuration read that joins its own rows by key
    // asks no setting. That matters where the configuration is kept in files: the read of the setting goes through a reader like this one.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<StringComparison>> JoinText<TOwner>(
        IReadOnlyList<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyList<JoinResolution> joins,
        IInMemoryJoinPolicy? joinPolicy,
        string containerName,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken)
    {
        if (!joins.Any(join => join.Conditions.Any(condition => DiffersOnlyInCase(
                Texts(SourceRows(rows, joins, join), condition.LeftField), Texts(join.Rows, condition.RightField)))))
            return Result<StringComparison>.Succeeded(StringComparison.Ordinal);

        if (joinPolicy is null)
            return Failure.From(RecordQueryLog<TOwner>.JoinPolicyMissing(logger, containerName));

        var ignoresCase = await joinPolicy.IgnoresCase(cancellationToken).ConfigureAwait(false);
        return ignoresCase.HasSucceeded(out var ignoresCaseValue)
            ? Result<StringComparison>.Succeeded(ignoresCaseValue ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
            : ignoresCase.PassUp<StringComparison>();
    }

    // The rows a join starts from: the queried rows, or those of the earlier join it continues from.
    private static IReadOnlyList<IReadOnlyDictionary<string, object?>> SourceRows(
        IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, IReadOnlyList<JoinResolution> joins, JoinResolution join) =>
        join.SourceContainerName is { } source
            ? joins.First(earlier => string.Equals(earlier.ParentContainerName, source, StringComparison.Ordinal)).Rows
            : rows;

    // A column's values as the text a text comparison reads them as (RecordRowMatcher); a row that holds none matches nothing.
    private static IEnumerable<string> Texts(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, string field) =>
        rows.Select(row => row.TryGetValue(field, out var value) ? Convert.ToString(value, CultureInfo.InvariantCulture) : null)
            .OfType<string>();

    private static bool DiffersOnlyInCase(IEnumerable<string> left, IEnumerable<string> right)
    {
        var spellings = left.Distinct(StringComparer.Ordinal).ToLookup(text => text, StringComparer.OrdinalIgnoreCase);
        return right.Any(text => spellings[text].Any(other => !string.Equals(other, text, StringComparison.Ordinal)));
    }

    private static List<IReadOnlyDictionary<string, object?>> MatchRows(
        IReadOnlyList<IReadOnlyDictionary<string, object?>> rows,
        IReadOnlyList<JoinResolution> joins,
        IFilterExpression? filter,
        string primaryContainerName,
        StringComparison joinText)
    {
        var matched = new List<IReadOnlyDictionary<string, object?>>();
        foreach (var row in rows)
        {
            var context = new Dictionary<string, IReadOnlyDictionary<string, object?>>(StringComparer.Ordinal);
            if (AnyPairing(row, joins, 0, context, filter, primaryContainerName, joinText))
                matched.Add(row);
        }

        return matched;
    }

    // Real INNER JOIN semantics across the whole chain: the row survives when ANY combination of joined
    // rows -- one per join, each matching the row it continues from -- satisfies the filter.
    private static bool AnyPairing(
        IReadOnlyDictionary<string, object?> row,
        IReadOnlyList<JoinResolution> joins,
        int index,
        Dictionary<string, IReadOnlyDictionary<string, object?>> context,
        IFilterExpression? filter,
        string primaryContainerName,
        StringComparison joinText)
    {
        if (index == joins.Count)
            return RecordRowMatcher.Matches(row, context, filter?.Root, primaryContainerName);

        var join = joins[index];
        var sourceRow = join.SourceContainerName is { } source ? context[source] : row;

        foreach (var parentRow in join.Rows)
        {
            if (!MeetsEvery(join.Conditions, sourceRow, parentRow, joinText))
                continue;

            context[join.ParentContainerName] = parentRow;
            if (AnyPairing(row, joins, index + 1, context, filter, primaryContainerName, joinText))
                return true;
        }

        context.Remove(join.ParentContainerName);
        return false;
    }

    // Every condition of a join must hold (FDW-6809). A missing or null value on either side matches nothing, as SQL's equality does.
    private static bool MeetsEvery(
        IReadOnlyList<(string LeftField, string RightField)> conditions,
        IReadOnlyDictionary<string, object?> sourceRow,
        IReadOnlyDictionary<string, object?> joinedRow,
        StringComparison joinText)
    {
        foreach (var (leftField, rightField) in conditions)
        {
            if (!sourceRow.TryGetValue(leftField, out var leftValue) || leftValue is null
                || !joinedRow.TryGetValue(rightField, out var rightValue) || !RecordRowMatcher.ValuesEqual(leftValue, rightValue, joinText))
                return false;
        }

        return true;
    }

    private sealed class JoinResolution
    {
        public JoinResolution(
            IDataContainer container,
            IReadOnlyList<IReadOnlyDictionary<string, object?>> rows,
            IReadOnlyList<(string LeftField, string RightField)> conditions,
            string parentContainerName,
            string? sourceContainerName)
        {
            Container = container;
            Rows = rows;
            Conditions = conditions;
            ParentContainerName = parentContainerName;
            SourceContainerName = sourceContainerName;
        }

        public IDataContainer Container { get; }

        public IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows { get; }

        public IReadOnlyList<(string LeftField, string RightField)> Conditions { get; }

        public string ParentContainerName { get; }

        public string? SourceContainerName { get; }
    }

    private static IReadOnlyList<IReadOnlyDictionary<string, object?>> ApplyOrdering(
        IReadOnlyList<IReadOnlyDictionary<string, object?>> rows,
        IOrderingExpression? ordering)
    {
        if (ordering is null || ordering.OrderedFields.Count == 0)
            return rows;

        IOrderedEnumerable<IReadOnlyDictionary<string, object?>>? sorted = null;
        foreach (var field in ordering.OrderedFields)
        {
            var name = field.PropertyName;
            Func<IReadOnlyDictionary<string, object?>, object?> key =
                row => row.TryGetValue(name, out var value) ? value : null;

            // A sort with no direction is ascending, as ORDER BY is (FDW-3580).
                bool ascending = field.Direction is null || field.Direction.IsAscending;
            sorted = sorted is null
                ? (ascending
                    ? rows.OrderBy(key, RowValueComparer.Instance)
                    : rows.OrderByDescending(key, RowValueComparer.Instance))
                : (ascending
                    ? sorted.ThenBy(key, RowValueComparer.Instance)
                    : sorted.ThenByDescending(key, RowValueComparer.Instance));
        }

        return sorted!.ToList();
    }

    private static IReadOnlyList<IReadOnlyDictionary<string, object?>> ApplyPaging(
        IReadOnlyList<IReadOnlyDictionary<string, object?>> rows,
        IPagingExpression? paging)
    {
        if (paging is null)
            return rows;

        IEnumerable<IReadOnlyDictionary<string, object?>> window = rows;
        if (paging.Skip > 0)
            window = window.Skip(paging.Skip);
        if (paging.Take is int take && take >= 0)
            window = window.Take(take);

        return ReferenceEquals(window, rows) ? rows : window.ToList();
    }

    private sealed class RowValueComparer : IComparer<object?>
    {
        public static readonly RowValueComparer Instance = new();

        public int Compare(object? x, object? y)
        {
            if (x is null && y is null) return 0;
            if (x is null) return -1;
            if (y is null) return 1;

            if (x is IComparable c && x.GetType() == y.GetType())
                return c.CompareTo(y);

            if (decimal.TryParse(x.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var dx)
                && decimal.TryParse(y.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var dy))
                return dx.CompareTo(dy);

            return string.Compare(x.ToString(), y.ToString(), StringComparison.OrdinalIgnoreCase);
        }
    }
}

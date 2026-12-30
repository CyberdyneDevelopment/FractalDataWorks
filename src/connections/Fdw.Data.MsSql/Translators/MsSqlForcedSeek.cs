using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Data.Abstractions;

namespace Fdw.Data.MsSql.Translators;

/// <summary>
/// The WHERE clause of a statement that forces an index seek (<c>FORCESEEK</c>): the close and the update in place of a configuration row (FDW-9487,
/// FDW-10448) and a claim. Only the key conditions are open to the seek; every condition on a true/false value is a row check.
/// </summary>
/// <remarks>
/// <c>FORCESEEK</c> asks for a seek on any index, not for a seek on the key. A configuration table has an index that leads with <c>IsCurrent</c>, so a statement that
/// states <c>[IsCurrent] = 1</c> beside its key lets SQL Server seek on that index. It does when the statistics show several retired rows and one current row under a
/// key, and the statement then takes an update lock on every current row of the table, so writers of different members wait on each other and deadlock (FDW-10108).
/// A condition inside a CASE cannot be sought on, so the key is the one thing left to seek on. A key whose only index is filtered on a true/false column, and a
/// statement with no key, have nothing to seek on: the server refuses them (Msg 8622, answered 500 MSSQL-61007) and never scans.
/// </remarks>
internal static class MsSqlForcedSeek
{
    /// <summary>The table hint of a write that forces a seek. SQL Server takes it on a table of the FROM clause, so the write updates an alias.</summary>
    internal const string TableHint = " WITH (FORCESEEK)";

    /// <summary>Writes the conditions of a statement that forces a seek: the key conditions as they are, and the true/false conditions and <paramref name="checks"/> as one row check.</summary>
    /// <param name="filter">The statement's filter, or <see langword="null"/> when it has none.</param>
    /// <param name="build">Writes the conditions it is given and adds their parameters to the statement.</param>
    /// <param name="checks">Conditions of the statement itself that no index may be sought on.</param>
    /// <returns>The conditions, without <c>WHERE</c>.</returns>
    internal static string Where(IFilterExpression? filter, Func<IFilterExpression, string> build, IReadOnlyList<string> checks)
    {
        var keys = new List<IFilterNode>();
        var flags = new List<IFilterNode>();
        if (filter?.Root is { } root)
            Sort(root, keys, flags);

        // A true/false condition is written as a literal and takes no parameter, so writing the conditions in two parts repeats no parameter.
        string[] rowChecks = [.. flags.Select(flag => build(new FilterExpression { Root = flag })), .. checks];
        string[] clauses =
        [
            build(new FilterExpression { Root = FilterGroup.AllOf(keys) }),
            rowChecks.Length == 0 ? string.Empty : $"CASE WHEN {string.Join(" AND ", rowChecks)} THEN 1 ELSE 0 END = 1",
        ];
        return string.Join(" AND ", clauses.Where(clause => clause.Length > 0));
    }

    // The conditions that must all hold, whatever the depth of their groups, each put with the key or with the row checks. An Or group stays whole, with the key.
    private static void Sort(IFilterNode node, List<IFilterNode> keys, List<IFilterNode> flags)
    {
        if (node is FilterGroup group && group.Operator == LogicalOperator.And)
        {
            foreach (var child in group.Nodes)
                Sort(child, keys, flags);
            return;
        }

        (node is FilterCondition { Value: bool, Operator: { RequiresValue: true, IsPatternMatch: false } } ? flags : keys).Add(node);
    }
}

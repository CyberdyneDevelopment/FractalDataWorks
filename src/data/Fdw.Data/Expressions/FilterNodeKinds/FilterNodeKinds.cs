using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;

namespace Fdw.Data;

/// <summary>The kinds of node a filter tree is made of: a condition, a group or a related rows test.</summary>
/// <remarks>A node of a type no kind holds is refused with an <see cref="InvalidOperationException"/>, never skipped or passed through.</remarks>
[TypeCollection(typeof(FilterNodeKindBase), typeof(IFilterNodeKind), typeof(FilterNodeKinds))]
[ExcludeFromCodeCoverage]
public abstract partial class FilterNodeKinds : TypeCollectionBase<FilterNodeKindBase, IFilterNodeKind>
{
    /// <summary>Lists the conditions at the leaves of a node, in order.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The conditions.</returns>
    public static IEnumerable<IFilterCondition> Conditions(IFilterNode node) => Held(node).Conditions(node);

    /// <summary>Rebuilds a node with each of its conditions replaced.</summary>
    /// <param name="node">The node.</param>
    /// <param name="rewriteCondition">Gives the condition that takes the place of one condition.</param>
    /// <returns>The rebuilt node.</returns>
    public static IFilterNode Rewrite(IFilterNode node, Func<IFilterCondition, IFilterCondition> rewriteCondition) =>
        Held(node).Rewrite(node, rewriteCondition);

    /// <summary>Tells whether a node is satisfied.</summary>
    /// <param name="node">The node.</param>
    /// <param name="satisfies">Tells whether one condition is satisfied.</param>
    /// <returns>True when the node is satisfied.</returns>
    public static bool Matches(IFilterNode node, Func<IFilterCondition, bool> satisfies) =>
        Held(node).Matches(node, satisfies);

    /// <summary>Lists the containers a node reads other than the one being filtered, outermost first.</summary>
    /// <param name="node">The node.</param>
    /// <returns>
    /// The container names; none for a node no kind holds, which states none here and is refused where the filter is translated, evaluated or keyed.
    /// </returns>
    public static IEnumerable<string> RelatedContainers(IFilterNode node)
    {
        var kind = Of(node);
        return ReferenceEquals(kind, NotFound) ? [] : kind.RelatedContainers(node);
    }

    /// <summary>Lists the conditions of a node, those over related rows included, each with the container it tests.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The conditions; none for a node no kind holds, which is refused where the filter is translated.</returns>
    public static IEnumerable<FilterConditionRead> Reads(IFilterNode node)
    {
        var kind = Of(node);
        return ReferenceEquals(kind, NotFound) ? [] : kind.Reads(node);
    }

    /// <summary>Finds the kind of a filter node.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The first kind that holds the node: Condition, Group or RelatedRows; <c>NotFound</c> for a node of any other type.</returns>
    public static IFilterNodeKind Of(IFilterNode node)
    {
        foreach (var kind in All())
        {
            if (kind.Holds(node))
            {
                return kind;
            }
        }

        return NotFound;
    }

    private static IFilterNodeKind Held(IFilterNode node)
    {
        var kind = Of(node);
        return ReferenceEquals(kind, NotFound)
            ? throw new InvalidOperationException($"A filter node of type '{node.GetType().Name}' is of no kind this collection holds; a query is built only from those.")
            : kind;
    }
}

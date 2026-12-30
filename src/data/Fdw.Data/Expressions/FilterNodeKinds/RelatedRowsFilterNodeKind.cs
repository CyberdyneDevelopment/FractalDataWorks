using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;

namespace Fdw.Data;

/// <summary>A related rows node: a test of whether rows of another container exist. What reads only the filtered row cannot walk, rewrite or evaluate it.</summary>
[TypeOption(typeof(FilterNodeKinds), "RelatedRows")]
[ExcludeFromCodeCoverage]
public sealed class RelatedRowsFilterNodeKind : FilterNodeKindBase
{
    /// <summary>Initializes a new instance of the <see cref="RelatedRowsFilterNodeKind"/> class.</summary>
    public RelatedRowsFilterNodeKind()
        : base("RelatedRows")
    {
    }

    /// <inheritdoc />
    public override bool Holds(IFilterNode node) => node is IRelatedRowsFilter;

    /// <inheritdoc />
    public override IEnumerable<IFilterCondition> Conditions(IFilterNode node) => throw Refused(node);

    /// <inheritdoc />
    public override IFilterNode Rewrite(IFilterNode node, Func<IFilterCondition, IFilterCondition> rewriteCondition) => throw Refused(node);

    /// <inheritdoc />
    public override bool Matches(IFilterNode node, Func<IFilterCondition, bool> satisfies) => throw Refused(node);

    /// <inheritdoc />
    public override IEnumerable<string> RelatedContainers(IFilterNode node)
    {
        var related = (IRelatedRowsFilter)node;
        yield return related.TargetContainerName;
        if (related.TargetFilter is { } inner)
        {
            foreach (var container in FilterNodeKinds.RelatedContainers(inner))
            {
                yield return container;
            }
        }
    }

    /// <inheritdoc />
    public override IEnumerable<FilterConditionRead> Reads(IFilterNode node)
    {
        var related = (IRelatedRowsFilter)node;
        return related.TargetFilter is { } inner
            ? FilterNodeKinds.Reads(inner).Select(read => read.Container is null ? read with { Container = related.TargetContainerName } : read)
            : [];
    }

    // Leaving the node out, or reading its fields as the filtered row's, would answer rows the filter does not select.
    private static InvalidOperationException Refused(IFilterNode node) =>
        new($"A related rows filter node reads the container '{((IRelatedRowsFilter)node).TargetContainerName}': it has no conditions of the filtered row to list, rewrite or evaluate.");
}

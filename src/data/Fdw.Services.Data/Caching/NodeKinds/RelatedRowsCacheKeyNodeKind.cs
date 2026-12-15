using System.Diagnostics.CodeAnalysis;
using System.Text;
using Fdw.Collections.Attributes;
using Fdw.Data.Abstractions;

namespace Fdw.Services.Data.Caching;

/// <summary>A related rows condition: the other container, how its rows relate, what they must meet and whether none may.</summary>
[TypeOption(typeof(CacheKeyNodeKinds), "RelatedRows")]
[ExcludeFromCodeCoverage]
public sealed class RelatedRowsCacheKeyNodeKind : CacheKeyNodeKindBase
{
    /// <summary>Initializes a new instance of the <see cref="RelatedRowsCacheKeyNodeKind"/> class.</summary>
    public RelatedRowsCacheKeyNodeKind()
        : base("RelatedRows")
    {
    }

    /// <inheritdoc />
    public override bool Holds(IFilterNode node) => node is IRelatedRowsFilter;

    /// <inheritdoc />
    public override void Write(StringBuilder text, IFilterNode node)
    {
        var related = (IRelatedRowsFilter)node;
        text.Append(related.Negated ? "n(" : "r(");
        CacheKeyText.Text(text, "t", related.TargetContainerName);
        foreach (var (left, right) in related.KeyConditions)
        {
            CacheKeyText.Text(text, "l", left);
            CacheKeyText.Text(text, "r", right);
        }

        if (related.TargetFilter is { } filter)
            CacheKeyNodeKinds.Append(text, filter);
        text.Append(')');
    }
}

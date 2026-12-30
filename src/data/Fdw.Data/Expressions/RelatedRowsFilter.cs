using System.Collections.Generic;
using Fdw.Data.Abstractions;

namespace Fdw.Data;

/// <summary>The related rows filter node: see <see cref="IRelatedRowsFilter"/>.</summary>
public sealed class RelatedRowsFilter : IRelatedRowsFilter
{
    /// <inheritdoc />
    public required string TargetContainerName { get; init; }

    /// <inheritdoc />
    public required IReadOnlyList<(string LeftField, string RightField)> KeyConditions { get; init; }

    /// <inheritdoc />
    public IFilterNode? TargetFilter { get; init; }

    /// <inheritdoc />
    public bool Negated { get; init; }
}

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;

namespace Fdw.Services.Calculations.Abstractions.CalculationSources;

/// <summary>
/// Base class for a <see cref="CalculationSourceTypes"/> option. Each concrete source owns its own
/// resolution strategy — see <c>extract-typecollection-strategy</c> (behavioral TypeOption per option).
/// </summary>
public abstract class CalculationSourceTypeBase : TypeOptionBase<CalculationSourceTypeBase>, ICalculationSourceType
{
    /// <summary>Initializes a new instance of the <see cref="CalculationSourceTypeBase"/> class.</summary>
    /// <param name="name">The source name (also the provenance value stamped on written records).</param>
    protected CalculationSourceTypeBase(string name) : base(name)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<IReadOnlyList<CalculationCatalogItem>>> List(
        CalculationSourceContext context,
        CancellationToken cancellationToken = default);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<CalculationCatalogItem>> Resolve(
        string name,
        CalculationSourceContext context,
        CancellationToken cancellationToken = default);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public abstract Task<Result<CalculationCatalogItem>> Resolve(
        Guid id,
        CalculationSourceContext context,
        CancellationToken cancellationToken = default);
}

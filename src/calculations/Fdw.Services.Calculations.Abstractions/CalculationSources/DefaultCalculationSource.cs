using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Calculations.Abstractions;
using Fdw.Calculations.Abstractions.CalculationTypeOptions;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions.ResultCodes;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Calculations.Abstractions.CalculationSources;

/// <summary>
/// The codified calculation source — surfaces the ship-with-code scalar aggregation operators
/// (Sum, Average, Count, Min, Max, Percentile) declared in <see cref="CalculationTypes"/>
/// (<c>Fdw.Calculations.Abstractions</c>). No <c>calc.CalculationEntity</c> rows are ever written
/// for this source; the operators live entirely in code.
/// </summary>
[TypeOption(typeof(CalculationSourceTypes), "Default")]
public sealed class DefaultCalculationSource : CalculationSourceTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="DefaultCalculationSource"/> class.</summary>
    public DefaultCalculationSource() : base("Default")
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public override Task<Result<IReadOnlyList<CalculationCatalogItem>>> List(
        CalculationSourceContext context,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<CalculationCatalogItem> items = CalculationTypes.All()
            .Select(ToCatalogItem)
            .ToList();

        return Task.FromResult<Result<IReadOnlyList<CalculationCatalogItem>>>(
            Result<IReadOnlyList<CalculationCatalogItem>>.Succeeded(items));
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(30000)]
    public override Task<Result<CalculationCatalogItem>> Resolve(
        string name,
        CalculationSourceContext context,
        CancellationToken cancellationToken = default)
    {
        var operatorType = CalculationTypes.ByName(name);
        if (operatorType == CalculationTypes.NotFound)
        {
            return Task.FromResult<Result<CalculationCatalogItem>>(
                Failure.From(CalculationEntityResultCodes.ByName("CalculationNotFound"), context.LoggerFactory.CreateLogger<DefaultCalculationSource>(),
                    ResultDetails.Create("Name", name)));
        }

        return Task.FromResult<Result<CalculationCatalogItem>>(
            Result<CalculationCatalogItem>.Succeeded(ToCatalogItem(operatorType)));
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(30000)]
    public override Task<Result<CalculationCatalogItem>> Resolve(
        Guid id,
        CalculationSourceContext context,
        CancellationToken cancellationToken = default)
    {
        return Task.FromResult<Result<CalculationCatalogItem>>(
            Failure.From(CalculationEntityResultCodes.ByName("CalculationNotFound"), context.LoggerFactory.CreateLogger<DefaultCalculationSource>(),
                ResultDetails.Create("Name", id.ToString())));
    }

    private CalculationCatalogItem ToCatalogItem(ICalculationType operatorType) => new()
    {
        Name = operatorType.Name,
        DisplayName = operatorType.Name,
        CalculationSource = Name,
        OperatorId = operatorType.Id,
        CalculationEntityId = null,
        OutputField = operatorType.Name,
        IsEnabled = true
    };
}

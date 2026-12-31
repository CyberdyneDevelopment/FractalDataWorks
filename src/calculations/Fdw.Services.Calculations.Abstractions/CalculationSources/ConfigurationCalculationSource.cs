using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions.ResultCodes;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Calculations.Abstractions.CalculationSources;

/// <summary>
/// The configured calculation source — surfaces <c>calc.CalculationEntity</c> rows written through
/// <see cref="ICalculationEntityService"/>, filtered to the rows this source itself wrote (its
/// <c>CalculationSource</c> column equals this option's own <c>Name</c>).
/// </summary>
[TypeOption(typeof(CalculationSourceTypes), "Configuration")]
public sealed class ConfigurationCalculationSource : CalculationSourceTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="ConfigurationCalculationSource"/> class.</summary>
    public ConfigurationCalculationSource() : base("Configuration")
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<IReadOnlyList<CalculationCatalogItem>>> List(
        CalculationSourceContext context,
        CancellationToken cancellationToken = default)
    {
        var result = await context.EntityService.ListCalculations(cancellationToken).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue) || resultValue is null)
            return result.PassUp<IReadOnlyList<CalculationCatalogItem>>();

        IReadOnlyList<CalculationCatalogItem> items = resultValue
            .Where(e => string.Equals(e.CalculationSource, Name, StringComparison.Ordinal))
            .Select(ToCatalogItem)
            .ToList();

        return Result<IReadOnlyList<CalculationCatalogItem>>.Succeeded(items);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<CalculationCatalogItem>> Resolve(
        string name,
        CalculationSourceContext context,
        CancellationToken cancellationToken = default)
    {
        var result = await context.EntityService.GetCalculation(name, cancellationToken).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue))
            return result.PassUp<CalculationCatalogItem>();

        var entity = resultValue!;
        if (!string.Equals(entity.CalculationSource, Name, StringComparison.Ordinal))
        {
            return Failure.From(CalculationEntityResultCodes.ByName("CalculationNotFound"), context.LoggerFactory.CreateLogger<ConfigurationCalculationSource>(),
                ResultDetails.Create("Name", name));
        }

        return Result<CalculationCatalogItem>.Succeeded(ToCatalogItem(entity));
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<CalculationCatalogItem>> Resolve(
        Guid id,
        CalculationSourceContext context,
        CancellationToken cancellationToken = default)
    {
        var result = await context.EntityService.GetCalculationById(id, cancellationToken).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue))
            return result.PassUp<CalculationCatalogItem>();

        var entity = resultValue!;
        if (!string.Equals(entity.CalculationSource, Name, StringComparison.Ordinal))
        {
            return Failure.From(CalculationEntityResultCodes.ByName("CalculationNotFound"), context.LoggerFactory.CreateLogger<ConfigurationCalculationSource>(),
                ResultDetails.Create("Name", id.ToString()));
        }

        return Result<CalculationCatalogItem>.Succeeded(ToCatalogItem(entity));
    }

    private CalculationCatalogItem ToCatalogItem(ICalculationEntity entity) => new()
    {
        Name = entity.Name,
        DisplayName = entity.Name,
        Description = entity.Description,
        CalculationSource = entity.CalculationSource,
        CalculationEntityId = entity.Id,
        OperatorId = null,
        RequiredInputFields = entity.Inputs.Select(i => i.InputAlias).ToList(),
        OutputField = entity.Output.ResultFieldName,
        IsEnabled = entity.IsEnabled
    };
}

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Calculations.Abstractions;
using Fdw.Services.Calculations.Abstractions.CalculationSources;
using Fdw.Services.Calculations.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Calculations;

/// <summary>
/// Default implementation of <see cref="ICalculationCatalogProvider"/>. Assembles the unified
/// calculation catalog by asking every registered <see cref="CalculationSourceTypes"/> option to
/// list/resolve its own entries — dispatch is always via <c>All()</c>/<c>ByName()</c>, never a
/// switch on the source name.
/// </summary>
public sealed class CalculationCatalogProvider : ICalculationCatalogProvider
{
    private readonly CalculationSourceContext _context;
    private readonly ILogger<CalculationCatalogProvider> _logger;

    /// <summary>Initializes a new instance of the <see cref="CalculationCatalogProvider"/> class.</summary>
    public CalculationCatalogProvider(ICalculationEntityService entityService, ILoggerFactory? loggerFactory)
    {
        var factory = loggerFactory ?? NullLoggerFactory.Instance;
        _context = new CalculationSourceContext(entityService, factory);
        _logger = factory.CreateLogger<CalculationCatalogProvider>();
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<CalculationCatalogItem>>> Get(
        CancellationToken cancellationToken = default)
    {
        try
        {
            CalculationCatalogLog<CalculationCatalogProvider>.CatalogRequested(_logger);

            var sources = CalculationSourceTypes.All();
            var items = new List<CalculationCatalogItem>();
            foreach (var source in sources)
            {
                var listResult = await source.List(_context, cancellationToken).ConfigureAwait(false);
                if (!listResult.HasSucceeded(out var list))
                {
                    CalculationCatalogLog<CalculationCatalogProvider>.SourceListFailed(_logger, source.Name);
                    return listResult.PassUp<IReadOnlyList<CalculationCatalogItem>>();
                }

                var sourceItems = list ?? [];
                CalculationCatalogLog<CalculationCatalogProvider>.SourceCatalogListed(_logger, source.Name, sourceItems.Count);
                items.AddRange(sourceItems);
            }

            CalculationCatalogLog<CalculationCatalogProvider>.CatalogAssembled(_logger, items.Count, sources.Count);
            return Result<IReadOnlyList<CalculationCatalogItem>>.Succeeded(items);
        }
        catch (Exception ex)
        {
            return Failure.From(CalculationCatalogLog<CalculationCatalogProvider>.CatalogAssemblyFailed(_logger, ex));
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<CalculationCatalogItem>> Get(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            foreach (var source in CalculationSourceTypes.All())
            {
                var result = await source.Resolve(id, _context, cancellationToken).ConfigureAwait(false);
                if (result.HasSucceeded(out _))
                    return result;

                // A source that does not hold the id answers a failure, and the next is asked; a cancel passes up whole (FDW-6830).
                if (!result.IsFailure)
                    return result;
            }

            return Failure.From(CalculationCatalogLog<CalculationCatalogProvider>.CalculationCatalogItemNotFound(_logger, "(any source)", id.ToString()));
        }
        catch (Exception ex)
        {
            return Failure.From(CalculationCatalogLog<CalculationCatalogProvider>.CatalogAssemblyFailed(_logger, ex));
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<CalculationCatalogItem>> Get(
        string source,
        string name,
        CancellationToken cancellationToken = default)
    {
        var sourceType = CalculationSourceTypes.ByName(source);
        if (sourceType == CalculationSourceTypes.NotFound)
        {
            return Task.FromResult<Result<CalculationCatalogItem>>(
                Failure.From(CalculationCatalogLog<CalculationCatalogProvider>.CalculationCatalogItemNotFound(_logger, source, name)));
        }

        return sourceType.Resolve(name, _context, cancellationToken);
    }
}

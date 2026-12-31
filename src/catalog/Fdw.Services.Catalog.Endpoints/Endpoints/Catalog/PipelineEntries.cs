using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Pipelines.Abstractions;

namespace Fdw.Services.Catalog.Endpoints;

/// <summary>Lists the pipelines as catalog entries (FDW-1681).</summary>
internal static class PipelineEntries
{
    /// <summary>Reads the pipelines.</summary>
    /// <param name="provider">The pipeline configuration provider.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The entries, or the failure of the read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<List<CatalogEntryDto>>> Read(IPipelineConfigurationProvider provider, CancellationToken cancellationToken)
    {
        var read = await provider.Get(ConfigurationLevels.RecordOnly, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
        {
            return read.PassUp<List<CatalogEntryDto>>();
        }

        return Result<List<CatalogEntryDto>>.Succeeded(readValue!
            .Select(pipeline => new CatalogEntryDto
            {
                EntityType = CatalogKinds.Pipeline,
                Name = pipeline.Name,
                Description = pipeline.Description,
                LastModified = pipeline.ModifyDate.UtcDateTime,
            })
            .ToList());
    }
}

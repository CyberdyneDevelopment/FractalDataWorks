using Fdw.Results;
using Fdw.Services.Abstractions;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Pipelines.Abstractions;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// The check on a graph draft that creating and validating must answer the same way: whether the name is taken (FDW-1095).
/// </summary>
public static class PipelineDraft
{
    /// <summary>Gets whether a pipeline with <paramref name="name"/> already exists.</summary>
    /// <param name="provider">The pipeline configuration provider.</param>
    /// <param name="name">The name the draft would take.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when the name is taken; a read that failed is passed up with its own code.</returns>
    public static async Task<IGenericResult<bool>> NameTaken(
        IPipelineConfigurationProvider provider, string name, CancellationToken cancellationToken = default)
    {
        var existing = await provider.Get(name, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        return existing.IsFailure ? existing.ToNewResult<bool>() : GenericResult<bool>.Success(existing.Value != null);
    }
}

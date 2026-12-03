using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>A pipeline.</summary>
[TypeOption(typeof(MapKindOptions), "Pipeline")]
[ExcludeFromCodeCoverage]
public sealed class PipelineMapKind : MapKindOptionBase
{
    /// <summary>Initializes a new instance of the <see cref="PipelineMapKind"/> class.</summary>
    public PipelineMapKind()
        : base("Pipeline")
    {
    }

    /// <inheritdoc />
    public override Task<IGenericResult<int?>> Count(MapCountProviders providers, ILogger logger, CancellationToken cancellationToken = default)
        => MapSummaryReader.Total(providers.Pipelines, cancellationToken);
}

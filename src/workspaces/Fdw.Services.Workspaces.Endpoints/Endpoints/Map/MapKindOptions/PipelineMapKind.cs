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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Task<Result<int?>> Count(MapCountProviders providers, ILogger logger, CancellationToken cancellationToken = default)
        => MapSummaryReader.Total(providers.Pipelines, cancellationToken);
}

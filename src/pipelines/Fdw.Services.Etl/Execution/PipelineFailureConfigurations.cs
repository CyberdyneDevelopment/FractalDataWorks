using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>Reads and disables a pipeline through the pipeline configuration provider (FDW-3864).</summary>
public sealed class PipelineFailureConfigurations : IPipelineFailureConfigurations
{
    private readonly IPipelineConfigurationProvider _pipelines;

    /// <summary>Initializes a new instance of the <see cref="PipelineFailureConfigurations"/> class.</summary>
    public PipelineFailureConfigurations(IPipelineConfigurationProvider pipelines)
    {
        _pipelines = pipelines;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<GraphPipelineConfiguration?>> Read(Guid pipelineId, CancellationToken cancellationToken = default)
    {
        // Record-only: disabling a pipeline reads the row, not its description; it needs no DescriptionLanguage (FDW-10803). The level and caller are unchanged.
        var read = await _pipelines.Get(pipelineId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        return !read.HasSucceeded(out var readValue)
            ? read.PassUp<GraphPipelineConfiguration?>()
            : (readValue as GraphPipelineConfiguration) is { } found ? Result<GraphPipelineConfiguration?>.Succeeded(found) : Result<GraphPipelineConfiguration?>.NoValue();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Disable(GraphPipelineConfiguration graph, CancellationToken cancellationToken = default)
    {
        graph.IsEnabled = false;
        return _pipelines.DisableByFailureRule(graph, cancellationToken);
    }
}

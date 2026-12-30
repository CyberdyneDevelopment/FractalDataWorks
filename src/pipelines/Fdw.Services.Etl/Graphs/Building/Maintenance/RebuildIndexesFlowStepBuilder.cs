using Fdw.Collections.Attributes;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Graphs.Building;

/// <summary>Builds a step that rebuilds indexes (FDW-10373).</summary>
[TypeOption(typeof(FlowStepBuilders), "RebuildIndexes")]
public sealed class RebuildIndexesFlowStepBuilder : MaintenanceFlowStepBuilderBase
{
    /// <summary>Initializes a new instance of the <see cref="RebuildIndexesFlowStepBuilder"/> class.</summary>
    public RebuildIndexesFlowStepBuilder() : base("RebuildIndexes")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(20954)]
    protected override Result<IMaintenanceCommand> Make(
        PipelineComponentConfiguration component, string? destination, MaintenanceTimeout timeout, ILogger<FlowBuildContext> logger) =>
        component is { ReorganizePercent: { } reorganize, RebuildPercent: { } rebuild, MinimumPages: { } pages }
            ? Result<IMaintenanceCommand>.Succeeded(
                new RebuildIndexesCommand(component.AllTables is true, TablesOf(component), reorganize, rebuild, pages, timeout))
            : NotStated(component, logger);
}

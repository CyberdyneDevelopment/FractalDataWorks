using Fdw.Collections.Attributes;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Graphs.Building;

/// <summary>Builds a step that updates statistics (FDW-10373).</summary>
[TypeOption(typeof(FlowStepBuilders), "UpdateStatistics")]
public sealed class UpdateStatisticsFlowStepBuilder : MaintenanceFlowStepBuilderBase
{
    /// <summary>Initializes a new instance of the <see cref="UpdateStatisticsFlowStepBuilder"/> class.</summary>
    public UpdateStatisticsFlowStepBuilder() : base("UpdateStatistics")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes]
    protected override Result<IMaintenanceCommand> Make(
        PipelineComponentConfiguration component, string? destination, MaintenanceTimeout timeout, ILogger<FlowBuildContext> logger) =>
        Result<IMaintenanceCommand>.Succeeded(new UpdateStatisticsCommand(component.AllTables is true, TablesOf(component), timeout));
}

using Fdw.Collections.Attributes;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Graphs.Building;

/// <summary>Builds a step that cycles an error log (FDW-10373).</summary>
[TypeOption(typeof(FlowStepBuilders), "CycleErrorLog")]
public sealed class CycleErrorLogFlowStepBuilder : MaintenanceFlowStepBuilderBase
{
    /// <summary>Initializes a new instance of the <see cref="CycleErrorLogFlowStepBuilder"/> class.</summary>
    public CycleErrorLogFlowStepBuilder() : base("CycleErrorLog")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes]
    protected override Result<IMaintenanceCommand> Make(
        PipelineComponentConfiguration component, string? destination, MaintenanceTimeout timeout, ILogger<FlowBuildContext> logger) =>
        Result<IMaintenanceCommand>.Succeeded(
            new CycleErrorLogCommand(component.ProcedureName is { } procedure ? ObjectOf(procedure) : null, timeout));
}

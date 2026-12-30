using Fdw.Collections.Attributes;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Graphs.Building;

/// <summary>Builds a step that backs up a transaction log (FDW-10373).</summary>
[TypeOption(typeof(FlowStepBuilders), "BackUpLog")]
public sealed class BackUpLogFlowStepBuilder : MaintenanceFlowStepBuilderBase
{
    /// <summary>Initializes a new instance of the <see cref="BackUpLogFlowStepBuilder"/> class.</summary>
    public BackUpLogFlowStepBuilder() : base("BackUpLog")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(20954)]
    protected override Result<IMaintenanceCommand> Make(
        PipelineComponentConfiguration component, string? destination, MaintenanceTimeout timeout, ILogger<FlowBuildContext> logger) =>
        destination is null
            ? NotStated(component, logger)
            : Result<IMaintenanceCommand>.Succeeded(new BackUpLogCommand(destination, timeout));
}

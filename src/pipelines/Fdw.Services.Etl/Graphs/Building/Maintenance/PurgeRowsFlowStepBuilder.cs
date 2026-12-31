using System;
using Fdw.Collections.Attributes;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Graphs.Building;

/// <summary>Builds a step that purges old rows (FDW-10373).</summary>
[TypeOption(typeof(FlowStepBuilders), "PurgeRows")]
public sealed class PurgeRowsFlowStepBuilder : MaintenanceFlowStepBuilderBase
{
    /// <summary>Initializes a new instance of the <see cref="PurgeRowsFlowStepBuilder"/> class.</summary>
    public PurgeRowsFlowStepBuilder() : base("PurgeRows")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(20954, 61100, 91010)]
    protected override Result<IMaintenanceCommand> Make(
        PipelineComponentConfiguration component, string? destination, MaintenanceTimeout timeout, ILogger<FlowBuildContext> logger)
    {
        if (component is not { PathName: { } path, ContainerName: { } table, DateColumn: { } column, AgeDays: { } days })
        {
            return NotStated(component, logger);
        }

        var now = DateTimeOffset.UtcNow;
        if (days < 1 || days > (now - DateTimeOffset.MinValue).Days)
        {
            return Invalid(component, $"it deletes rows from an age of {days} days, which is not at least one day or is before the first date there is", logger);
        }

        var batch = Tuning(component, component.BatchSize, PurgeRowsComponentType.BatchSizeDefault, logger);
        return !batch.HasSucceeded(out var size)
            ? batch.PassUp<IMaintenanceCommand>()
            : Result<IMaintenanceCommand>.Succeeded(
                new PurgeRowsCommand(new MaintainedObject(path, table), column, now.AddDays(-days), component.DateTimeZone, size, timeout));
    }
}

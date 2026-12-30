using Fdw.Collections;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Pipelines;

namespace Fdw.Services.Etl.Graphs;

/// <summary>
/// The Maintenance pipeline type (FDW-10371): the Pipeline domain's implementation named <c>Maintenance</c>, a graph pipeline that looks after a data store and moves
/// no rows. It is queued for the host's executor, so it runs from a schedule and is recorded as a <see cref="GraphPipelineType"/> run is.
/// </summary>
/// <remarks>
/// A closing of <see cref="GraphPipelineTypeBase{TIn, TOut}"/> as the other two are, so its row is the <see cref="GraphPipelineConfiguration"/>. What differs is the
/// components it takes: see <see cref="Admits"/>.
/// </remarks>
[Implementation(typeof(PipelineTypes), OptionName)]
public sealed class MaintenancePipelineType : GraphPipelineTypeBase<PipelineExecutionOptions, IEtlPipelineExecutionResult>
{
    /// <summary>The name a pipeline's domain row gives this implementation.</summary>
    public const string OptionName = "Maintenance";

    /// <summary>Initializes a new instance of the <see cref="MaintenancePipelineType"/> class. The instance is made by the module initializer that collects
    /// <see cref="PipelineTypes"/>.</summary>
    public MaintenancePipelineType()
        : base(
            name: OptionName,
            displayName: OptionName,
            description: "Maintenance pipeline: steps that look after a data store, with loops and conditions around them; it moves no rows",
            runModeName: "Queued")
    {
        Registration((builder, loggerFactory) => GraphRegistration(this, builder, loggerFactory));
        Initialization((host, loggerFactory) => GraphInitialization(this, host, loggerFactory));
    }

    /// <inheritdoc />
    /// <remarks>
    /// A component that moves no rows: a maintenance step, or an action, loop, decision or container that steers the steps around it. A source, a transformation, a
    /// join and a destination are refused.
    /// </remarks>
    public override bool Admits(IComponentType componentType) => componentType.IsAction;
}

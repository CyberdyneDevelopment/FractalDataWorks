using System;
using System.Collections.Generic;
using Fdw.Collections;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;

namespace Fdw.Services.Etl.Graphs.Building;

/// <summary>
/// Turns one stored component of a graph into the flow component that runs it (FDW-1396). One builder per
/// <c>ComponentTypes</c> option, found by the option's name.
/// </summary>
public interface IFlowComponentBuilder : ITypeOption<int, IFlowComponentBuilder>
{
    /// <summary>
    /// Gets the build contributions this kind's builder needs from the host (FDW-6132), by contribution type. A builder from another package names the
    /// <c>IFlowBuildContribution</c> types its package registers and reads each from the build context; FDW's own builders need none.
    /// </summary>
    IReadOnlyList<Type> Needs { get; }

    /// <summary>Builds the flow component of a stored component whose settings have been checked against its kind.</summary>
    /// <param name="component">The stored component.</param>
    /// <param name="context">What the run builds with.</param>
    /// <returns>The flow component, or the failure that says what the component's settings get wrong.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    Result<IFlowComponent> Build(PipelineComponentConfiguration component, FlowBuildContext context);
}

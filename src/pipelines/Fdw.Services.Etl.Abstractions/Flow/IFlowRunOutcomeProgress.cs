using System;
using System.Collections.Generic;
using Fdw.Results;

namespace Fdw.Services.Etl.Abstractions.Flow;

/// <summary>
/// A progress that is also told how a component ended (FDW-7477): the failed result of a component that failed, so what judges the component can read the code of
/// what it called. A flow executor calls this member instead of the others on a progress that implements it.
/// </summary>
public interface IFlowRunOutcomeProgress : IFlowRunTimedProgress
{
    /// <summary>Tells that a component finished, how long it ran and, when it failed, its failed result.</summary>
    /// <param name="component">The component.</param>
    /// <param name="links">The count of every link in the flow.</param>
    /// <param name="runTime">How long it ran.</param>
    /// <param name="failure">The failed result the component ended with, or a success when it succeeded or failed only because the run had already stopped.</param>
    void ComponentFinished(IFlowComponent component, IReadOnlyList<FlowLinkCount> links, TimeSpan runTime, Result failure);
}

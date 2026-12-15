using System;
using Fdw.Results;

namespace Fdw.Services.Etl.Abstractions.Flow;

/// <summary>What the executor tells when a stage of a flow has ended (FDW-9639): every component of its stage number has finished.</summary>
/// <param name="Stage">The stage number; 0 for the components that have none.</param>
/// <param name="EndedAt">When the stage ended: the end of the last of its components to end.</param>
/// <param name="Report">What the flow has done so far: every component that has finished, the counts of the links, and the rows rejected so far.</param>
/// <param name="Outcome">How the flow stands when the stage ended: the first failure of a component, or a success while none has failed.</param>
public sealed record FlowStageEnd(int Stage, DateTimeOffset EndedAt, FlowRunReport Report, IGenericResult Outcome);

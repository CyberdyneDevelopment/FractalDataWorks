using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.Policies;

namespace Fdw.Operations.Evaluations.ExecutionMonitor;

/// <summary>
/// A schedule watched between its fires: its ScheduleFire items. A fire is due at the time the schedule's trigger states, which the ScheduleWatch subject reports as its
/// next fire; a fire's run is judged on the pipeline, so no run time is judged here.
/// </summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(ExecutionWatches), "ScheduleWatch")]
public sealed class ScheduleExecutionWatch : ExecutionWatchBase
{
    /// <summary>Initializes a new instance of the <see cref="ScheduleExecutionWatch"/> class.</summary>
    public ScheduleExecutionWatch()
        : base("ScheduleWatch", "A schedule's fires: late, or due and not seen.", "ScheduleFire", judgesRunTime: false)
    {
    }

    /// <inheritdoc/>
    public override DateTimeOffset? DueAt(IEvaluationSubject subject) => subject is ScheduleWatch watch ? watch.NextFireAt : null;

    /// <inheritdoc/>
    /// <remarks>A fire waits from the time it was due, which the schedule fire recorder states on every fire item.</remarks>
    public override DateTimeOffset? WaitedFrom(IExecutionItem item) => item.DueAt;
}

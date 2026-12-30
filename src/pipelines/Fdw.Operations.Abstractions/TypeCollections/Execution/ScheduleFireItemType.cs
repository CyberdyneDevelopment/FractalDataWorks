using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.TypeCollections.Execution;

/// <summary>
/// ScheduleFire - one fire of a schedule (FDW-9505): opened when the schedule fires, with the schedule's Id as its subject and the scheduled fire time as
/// when it was due, and closed with the outcome of the fire. A run the fire starts is its child, so a run says which fire started it.
/// </summary>
/// <remarks>
/// A root (level 0): nothing starts a fire but its schedule. It contains the Job it starts (level 1) and nothing of its own type.
/// It hands its work on: the fire ends when its run is handed to the ETL host, and the run is the root of its own tree, so the run's stages are
/// found under the run and the run, not the fire, is reported to the notification rules when it ends.
/// </remarks>
[TypeOption(typeof(ExecutionItemTypes), "ScheduleFire", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ScheduleFireItemType : ExecutionItemTypeBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ScheduleFireItemType"/> class.
    /// </summary>
    public ScheduleFireItemType()
        : base(
            name: "ScheduleFire",
            displayName: "Schedule fire",
            hierarchyLevel: 0,
            canHaveChildren: true,
            canHaveParent: false,
            canContainSelf: false,
            subjectKind: ExecutionSubjectKinds.Schedule,
            handsWorkOn: true,
            changePermission: "pipelines:execute")
    {
    }
}

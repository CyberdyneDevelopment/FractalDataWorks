using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Collections;

namespace Fdw.Operations.Policies;

/// <summary>The PauseSchedule policy type (FDW-9493). Pauses the schedule: until a person enables it again, or for the minutes the policy states; a run it already started finishes.</summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(PolicyTypes), "PauseSchedule")]
public sealed class PauseSchedulePolicyType : PolicyTypeOptionBase<PauseSchedulePolicy, PauseSchedulePolicyFactory, PauseSchedulePolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="PauseSchedulePolicyType"/> class.</summary>
    public PauseSchedulePolicyType()
        : base(
            "PauseSchedule",
            "Pause schedule",
            "Pauses the schedule: until a person enables it again, or for the minutes the policy states; a run it already started finishes.",
            actsOn: ["ScheduleFire", "ScheduleWatch"],
            actsAt: "OnFire",
            configurationFields: [
                new("PauseKind", typeof(string), true, "How long the schedule is paused.", [.. PauseKinds.All().Select(kind => kind.Name)]),
                new("PauseMinutes", typeof(int), false, "The minutes the schedule is paused, for ForDuration only.", []),
            ])
    {
    }
}

using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Scheduling.Abstractions.OptionTypes.TriggerTypeImplementations;

/// <summary>
/// Interval trigger type that executes at regular intervals.
/// </summary>
[TypeOption(typeof(TriggerTypes), "Interval", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class Interval : TriggerTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="Interval"/> class.</summary>
    public Interval() : base("Interval", requiresSchedule: true, isImmediate: false, description: "Recurring execution at a fixed interval (seconds, minutes, hours, or days)")
    {
    }
}

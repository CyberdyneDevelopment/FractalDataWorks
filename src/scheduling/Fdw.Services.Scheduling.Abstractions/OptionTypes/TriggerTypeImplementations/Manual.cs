using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Scheduling.Abstractions.OptionTypes.TriggerTypeImplementations;

/// <summary>
/// Manual trigger type that executes only when manually triggered by a user or system.
/// </summary>
[TypeOption(typeof(TriggerTypes), "Manual", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class Manual : TriggerTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="Manual"/> class.</summary>
    public Manual() : base("Manual", requiresSchedule: false, isImmediate: true, description: "Execution started on request by a person or a call, never by a clock")
    {
    }
}

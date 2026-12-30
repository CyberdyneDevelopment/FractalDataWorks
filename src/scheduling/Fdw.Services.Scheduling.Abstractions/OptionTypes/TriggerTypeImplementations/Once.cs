using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Scheduling.Abstractions.OptionTypes.TriggerTypeImplementations;

/// <summary>
/// Once trigger type that executes at a specific date and time only once.
/// </summary>
[TypeOption(typeof(TriggerTypes), "Once", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class Once : TriggerTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="Once"/> class.</summary>
    public Once() : base("Once", requiresSchedule: false, isImmediate: false, description: "Single execution at a specific date and time")
    {
    }
}

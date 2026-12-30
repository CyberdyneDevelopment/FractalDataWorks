using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Scheduling.Abstractions.OptionTypes.TriggerTypeImplementations;

/// <summary>
/// Cron trigger type that uses cron expressions for time-based scheduling.
/// </summary>
[TypeOption(typeof(TriggerTypes), "Cron", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class Cron : TriggerTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="Cron"/> class.</summary>
    public Cron() : base("Cron", requiresSchedule: true, isImmediate: false, description: "Time-based scheduling using a cron expression")
    {
    }
}

using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Scheduling.Abstractions.OptionTypes.TriggerTypeImplementations;

/// <summary>
/// Event trigger type that executes when a named event is raised.
/// </summary>
[TypeOption(typeof(TriggerTypes), "Event", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class Event : TriggerTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="Event"/> class.</summary>
    public Event() : base("Event", requiresSchedule: false, isImmediate: true, description: "Execution triggered by a named application event")
    {
    }
}

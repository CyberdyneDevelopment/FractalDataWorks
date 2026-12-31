using Fdw.Collections;

namespace Fdw.Services.Scheduling.Abstractions.OptionTypes;

/// <summary>
/// Abstract base class for trigger types that define HOW a schedule determines WHEN to execute.
/// </summary>
public abstract class TriggerTypeBase : TypeOptionBase<TriggerTypeBase>, ITypeOption<int, TriggerTypeBase>, ITriggerType
{
    /// <summary>
    /// Gets a value indicating whether this trigger type requires schedule persistence.
    /// </summary>
    /// <value>
    /// <c>true</c> if the trigger type needs to store schedule state between executions;
    /// <c>false</c> if it's stateless or ephemeral.
    /// </value>
    /// <remarks>
    /// <list type="bullet">
    ///   <item><description><strong>Requires schedule</strong>: Cron, Interval, Once (need to track next execution)</description></item>
    ///   <item><description><strong>No schedule needed</strong>: Manual, Event (triggered externally)</description></item>
    /// </list>
    /// </remarks>
    public bool RequiresSchedule { get; }

    /// <summary>
    /// Gets a value indicating whether this trigger type executes immediately upon creation.
    /// </summary>
    /// <value>
    /// <c>true</c> if the trigger should fire immediately when first created;
    /// <c>false</c> if it waits for its calculated next execution time.
    /// </value>
    /// <remarks>
    /// <list type="bullet">
    ///   <item><description><strong>Immediate execution</strong>: Manual, Immediate, Event-driven triggers</description></item>
    ///   <item><description><strong>Scheduled execution</strong>: Cron, Interval, Once (wait for proper time)</description></item>
    /// </list>
    /// </remarks>
    public bool IsImmediate { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="TriggerTypeBase"/> class.
    /// </summary>
    /// <param name="name">The name of this trigger type.</param>
    /// <param name="requiresSchedule">Whether this trigger type requires schedule persistence.</param>
    /// <param name="isImmediate">Whether this trigger type executes immediately upon creation.</param>
    /// <param name="description">What this trigger type does, in one sentence a person reads when choosing a schedule type.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="name"/> is null.</exception>
    /// <remarks>
    /// The constructor validates that the name is not null and initializes the trigger type
    /// characteristics that determine its scheduling behavior.
    /// </remarks>
    protected TriggerTypeBase(string name, bool requiresSchedule, bool isImmediate, string description)
        : base(name, name, description, string.Empty)
    {
        RequiresSchedule = requiresSchedule;
        IsImmediate = isImmediate;
    }
}

namespace Fdw.Services.Scheduling.Abstractions.OptionTypes;

/// <summary>
/// Interface defining the contract for trigger type enum options in the scheduling system.
/// </summary>
public interface ITriggerType
{
    /// <summary>
    /// Gets what this trigger type does, in one sentence a person reads when choosing a schedule type.
    /// </summary>
    string Description { get; }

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
    bool RequiresSchedule { get; }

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
    bool IsImmediate { get; }

    /// <summary>
    /// Gets the unique identifier for this enum value.
    /// </summary>
    int Id { get; }

    /// <summary>
    /// Gets the name of this enum value.
    /// </summary>
    string Name { get; }
}

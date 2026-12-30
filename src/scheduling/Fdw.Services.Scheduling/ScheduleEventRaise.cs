using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Scheduling.Abstractions;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Services.Scheduling.Clients.Abstractions;
using TriggerKinds = Fdw.Services.Scheduling.Abstractions.OptionTypes.TriggerTypeImplementations;

namespace Fdw.Services.Scheduling;

/// <summary>
/// What raising a schedule event does (FDW-8220): which schedules wait for it, and firing each of them through a scheduling engine.
/// </summary>
/// <remarks>
/// Used by the raise-event endpoint, and by host code that raises an event in process. Each fire goes through the engine's
/// <see cref="IFrameworkSchedulingService.TriggerSchedule"/>, so it is recorded as a Manual fire.
/// </remarks>
public static class ScheduleEventRaise
{
    /// <summary>
    /// The enabled Event schedules whose event name is exactly the one raised (ordinal), in name order so an answer reads the same on every raise.
    /// </summary>
    /// <param name="schedules">The schedules to look among.</param>
    /// <param name="eventName">The event raised.</param>
    /// <returns>The schedules waiting for the event; none when nothing waits for it.</returns>
    public static IReadOnlyList<IScheduleImplementationConfiguration> Waiting(IReadOnlyList<IScheduleImplementationConfiguration> schedules, string eventName) =>
        [.. schedules
            .Where(s => s.IsEnabled
                && string.Equals(s.ScheduleType, nameof(TriggerKinds.Event), StringComparison.Ordinal)
                && string.Equals(s.EventName, eventName, StringComparison.Ordinal))
            .OrderBy(s => s.Name, StringComparer.Ordinal)];

    /// <summary>
    /// The schedules a read of the list answered without, each as a schedule the raise did not fire, with the refusal that left it out (FDW-8360).
    /// </summary>
    /// <param name="loaded">The messages of the list read's success.</param>
    /// <returns>One entry for each schedule left out; none when every schedule was read.</returns>
    public static IReadOnlyList<ScheduleNotFired> Unread(IEnumerable<IGenericMessage> loaded) =>
        [.. loaded.OfType<LeftOutListMemberMessage>()
            .Select(message => new ScheduleNotFired { Name = message.Member.Name, Code = message.Member.Code, Message = message.Member.Message })];

    /// <summary>
    /// Fires each waiting schedule and says which fired and which could not, each with its reason; one that cannot fire does not stop the others.
    /// </summary>
    /// <param name="eventName">The event raised.</param>
    /// <param name="waiting">The schedules waiting for it (see <see cref="Waiting"/>).</param>
    /// <param name="engine">The engine that fires them.</param>
    /// <param name="cancellationToken">A token to cancel the operation; a cancel stops the raise and is passed up as it came.</param>
    /// <returns>What the raise did, or the cancel.</returns>
    [ReturnsResultCodeRange(20000, 49999)]
    [ReturnsResultCodeRange(60000, 99999)]
    public static async Task<Result<ScheduleEventAnswer>> Fire(
        string eventName,
        IReadOnlyList<IScheduleImplementationConfiguration> waiting,
        IFrameworkSchedulingService engine,
        CancellationToken cancellationToken = default)
    {
        var answer = new ScheduleEventAnswer { EventName = eventName };
        foreach (var schedule in waiting)
        {
            var fired = await engine.TriggerSchedule(ScheduleKeys.Of(schedule), cancellationToken).ConfigureAwait(false);
            if (fired.IsSuccess)
            {
                answer.Fired.Add(schedule.Name);
                continue;
            }

            // A cancel is never recorded as a schedule that could not fire.
            if (fired.IsCancelled)
            {
                return fired.PassUp<ScheduleEventAnswer>();
            }

            var reason = fired.FailureReason();
            answer.NotFired.Add(new ScheduleNotFired { Name = schedule.Name, Code = reason.Code, Message = reason.Message });
        }

        return Result<ScheduleEventAnswer>.Succeeded(answer);
    }
}

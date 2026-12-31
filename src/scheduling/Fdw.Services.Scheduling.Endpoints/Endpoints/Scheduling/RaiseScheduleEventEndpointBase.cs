using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Scheduling.Abstractions;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Services.Scheduling.Clients.Abstractions;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Scheduling.Endpoints;

/// <summary>
/// Raises a schedule event (FDW-8220): <c>POST /schedules/events/{EventName}</c>. Every enabled Event schedule whose event name is exactly this name
/// fires now, through the host's one engine, and is recorded as a Manual fire.
/// </summary>
/// <remarks>
/// <para>
/// A schedule the host cannot read (an implementation nothing is attached under) is answered in <c>NotFired</c> with its code on every raise, since whether it
/// waits for the event cannot be known (FDW-8360).
/// </para>
/// <para>
/// Why 202 with what was fired: each fire is queued and its run's outcome is the schedule's history; the answer says which schedules the event fired and
/// which it could not, each with its reason, so one schedule that cannot fire does not hide the others.
/// </para>
/// <para>
/// Why an event no schedule waits for is not an error: a system raises its events whether or not anything listens. An empty event name is refused.
/// The permission is <c>schedules:execute</c>, the right to fire schedules.
/// </para>
/// </remarks>
/// <typeparam name="TConfig">The schedule configuration type the host stores.</typeparam>
public abstract class RaiseScheduleEventEndpointBase<TConfig> : Endpoint<RaiseScheduleEventRequest, ScheduleEventAnswer>
    where TConfig : class, IScheduleImplementationConfiguration
{
    private readonly ScheduleConfigurationProvider _provider;
    private readonly ISchedulerServiceProvider _schedulers;

    /// <summary>Initializes a new instance of the <see cref="RaiseScheduleEventEndpointBase{TConfig}"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="provider">The schedule configuration provider the waiting schedules are read from.</param>
    /// <param name="schedulers">The provider of the host's scheduling engine.</param>
    protected RaiseScheduleEventEndpointBase(ILogger<RaiseScheduleEventEndpointBase<TConfig>> logger, ScheduleConfigurationProvider provider, ISchedulerServiceProvider schedulers)
    {
        Logger = logger;
        _provider = provider;
        _schedulers = schedulers;
    }

    /// <summary>Gets the route segment and permission resource of the schedules.</summary>
    protected virtual string ResourceName => "schedules";

    /// <summary>Gets the permission a caller needs to raise a schedule event.</summary>
    protected virtual string ExecutePolicy => $"{ResourceName}:execute";

    /// <summary>Gets the logger.</summary>
    protected new ILogger<RaiseScheduleEventEndpointBase<TConfig>> Logger { get; }

    /// <inheritdoc />
    public override void Configure()
    {
        Post($"/{ResourceName}/events/{{EventName}}");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(ExecutePolicy);
#endif
        Summary(s =>
        {
            s.Summary = $"Raise an event that fires the {ResourceName} waiting for it";
            s.Description = $"Fires now every enabled Event entry of {ResourceName} whose event name is the one raised, and says which were fired and which were not.";
        });
    }

    /// <inheritdoc />
    public override async Task HandleAsync(RaiseScheduleEventRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.EventName))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(SchedulingAnswerLog<RaiseScheduleEventEndpointBase<TConfig>>.ScheduleEventNameMissing(Logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        // Lean (as the reconciliation pass reads them): the kind, the enabled flag and the event name decide which schedules wait; nothing read is saved.
        var rows = await _provider.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(rows, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (rowsValue is not { } schedules)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(rows.NoValueReason()), HttpContext)).ConfigureAwait(false);
            return;
        }

        var waiting = ScheduleEventRaise.Waiting(schedules, req.EventName);
        // A schedule the read answered without may or may not wait for this event; it is stated as not fired, with why (FDW-8360).
        var unread = ScheduleEventRaise.Unread(rows.Messages);
        SchedulingAnswerLog<RaiseScheduleEventEndpointBase<TConfig>>.ScheduleEventRaised(Logger, req.EventName, waiting.Count);
        if (waiting.Count == 0)
        {
            await Send.ResultAsync(TypedResults.Accepted((string?)null, new ScheduleEventAnswer { EventName = req.EventName, NotFired = [.. unread] }))
                .ConfigureAwait(false);
            return;
        }

        var engine = await HostSchedulingEngine.One(_schedulers, count => SchedulingAnswerLog<RaiseScheduleEventEndpointBase<TConfig>>.ScheduleEventSchedulerNotOne(Logger, req.EventName, count), ct).ConfigureAwait(false);
        if (!engine.HasSucceeded(out var engineValue) || engineValue is not { } found)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(engine, HttpContext)).ConfigureAwait(false);
            return;
        }

        var raised = await ScheduleEventRaise.Fire(req.EventName, waiting, found, ct).ConfigureAwait(false);
        if (!raised.HasSucceeded(out var raisedValue) || raisedValue is not { } answer)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(raised, HttpContext)).ConfigureAwait(false);
            return;
        }

        foreach (var schedule in unread)
        {
            answer.NotFired.Add(schedule);
        }

        await Send.ResultAsync(TypedResults.Accepted((string?)null, answer)).ConfigureAwait(false);
    }
}

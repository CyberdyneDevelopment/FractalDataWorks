using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Scheduling.Abstractions;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Scheduling.Endpoints;

/// <summary>
/// Fires an enabled schedule now, whatever its kind (FDW-8219): <c>POST /schedules/{Name}/fire</c>. A Manual schedule has no other way to run.
/// </summary>
/// <remarks>
/// <para>
/// Why 202 Accepted and no body: the engine queues the fire and the pipeline runs on the ETL host, so the answer says the fire was handed over, not
/// how the run went. The run is recorded in the schedule's history as a Manual fire, and it acts as the schedule's runs always do.
/// </para>
/// <para>
/// Why its own permission (<c>schedules:execute</c>): changing a schedule and running it are different rights. A schedule that is not there, or that
/// the caller cannot see, is answered not found; a disabled schedule is refused, because disabling it is how a person says it must not run.
/// </para>
/// <para>
/// Why exactly one scheduler: a host runs one engine, and the scheduler rows give no column saying which engine owns a schedule. A host whose
/// configuration gives it none, or more than one, is refused with its own code rather than one picked.
/// </para>
/// </remarks>
/// <typeparam name="TConfig">The schedule configuration type the host stores.</typeparam>
public abstract class FireScheduleEndpointBase<TConfig> : Endpoint<ScheduleNameRequest>
    where TConfig : class, IScheduleImplementationConfiguration
{
    private readonly ScheduleConfigurationProvider _provider;
    private readonly ISchedulerServiceProvider _schedulers;

    /// <summary>Initializes a new instance of the <see cref="FireScheduleEndpointBase{TConfig}"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="provider">The schedule configuration provider the schedule is read from.</param>
    /// <param name="schedulers">The provider of the host's scheduling engine.</param>
    protected FireScheduleEndpointBase(ILogger<FireScheduleEndpointBase<TConfig>> logger, ScheduleConfigurationProvider provider, ISchedulerServiceProvider schedulers)
    {
        Logger = logger;
        _provider = provider;
        _schedulers = schedulers;
    }

    /// <summary>Gets the route segment and permission resource of the schedules.</summary>
    protected virtual string ResourceName => "schedules";

    /// <summary>Gets the permission a caller needs to fire a schedule.</summary>
    protected virtual string ExecutePolicy => $"{ResourceName}:execute";

    /// <summary>Gets the logger.</summary>
    protected new ILogger<FireScheduleEndpointBase<TConfig>> Logger { get; }

    /// <inheritdoc />
    public override void Configure()
    {
        Post($"/{ResourceName}/{{Name}}/fire");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(ExecutePolicy);
#endif
        Summary(s =>
        {
            s.Summary = $"Fire one of the {ResourceName} now";
            s.Description = $"Fires an enabled {ResourceName} entry now, whatever its kind; the run is recorded in its history as a Manual fire.";
        });
    }

    /// <inheritdoc />
    public override async Task HandleAsync(ScheduleNameRequest req, CancellationToken ct)
    {
        var existing = await _provider.Get(req.Name, ct).ConfigureAwait(false);
        if (!existing.HasSucceeded(out var existingValue))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(existing, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (existingValue is not { } schedule)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(SchedulingAnswerLog<FireScheduleEndpointBase<TConfig>>.FireScheduleNotFound(Logger, req.Name)), HttpContext)).ConfigureAwait(false);
            return;
        }

        if (!schedule.IsEnabled)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(SchedulingAnswerLog<FireScheduleEndpointBase<TConfig>>.FireScheduleDisabled(Logger, schedule.Name)), HttpContext)).ConfigureAwait(false);
            return;
        }

        var fired = await Fire(schedule, ct).ConfigureAwait(false);
        if (!fired.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(fired, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.ResultAsync(TypedResults.Accepted((string?)null)).ConfigureAwait(false);
    }

    /// <summary>
    /// Hands the schedule to the host's one engine to fire now (its <see cref="IFrameworkSchedulingService.TriggerSchedule"/>).
    /// </summary>
    /// <param name="schedule">The enabled schedule to fire.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when the engine took the fire, or why it did not.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [ReturnsResultCodes(10010)]
    protected virtual async Task<Result> Fire(IScheduleImplementationConfiguration schedule, CancellationToken cancellationToken = default)
    {
        var engine = await HostSchedulingEngine.One(_schedulers, count => SchedulingAnswerLog<FireScheduleEndpointBase<TConfig>>.FireSchedulerNotOne(Logger, schedule.Name, count), cancellationToken).ConfigureAwait(false);
        if (!engine.HasSucceeded(out var engineValue) || engineValue is not { } found)
        {
            return engine.PassUp();
        }

        return await found.TriggerSchedule(ScheduleKeys.Of(schedule), cancellationToken).ConfigureAwait(false);
    }
}

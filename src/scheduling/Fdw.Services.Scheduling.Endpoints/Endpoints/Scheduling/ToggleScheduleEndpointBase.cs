using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Fdw.Results;

namespace Fdw.Services.Scheduling.Endpoints;

/// <summary>
/// Generic base endpoint for toggling a schedule's enabled/disabled status.
/// </summary>
/// <typeparam name="TConfig">The concrete schedule configuration type.</typeparam>
public abstract class ToggleScheduleEndpointBase<TConfig> : Endpoint<ToggleScheduleRequest, ScheduleDetailDto>
    where TConfig : class, IScheduleImplementationConfiguration
{
    /// <summary>Initializes a new instance of the <see cref="ToggleScheduleEndpointBase{TConfig}"/> class.</summary>
        private readonly ScheduleConfigurationProvider _provider;

    /// <summary>Initializes a new instance of the <see cref="ToggleScheduleEndpointBase{TConfig}"/> class.</summary>
    protected ToggleScheduleEndpointBase(ILogger<ToggleScheduleEndpointBase<TConfig>> logger, ScheduleConfigurationProvider provider)
    {
        Logger = logger;
        _provider = provider;
    }


    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected virtual string ResourceName => "schedules";

    /// <summary>Gets the authorization policy name for write operations.</summary>
    protected virtual string WritePolicy => $"{ResourceName}:write";

    /// <summary>Gets the logger instance. Resolved during HandleAsync.</summary>
    protected new ILogger<ToggleScheduleEndpointBase<TConfig>> Logger { get; }

    /// <summary>Configures the endpoint route, policies, and OpenAPI metadata.</summary>
    public override void Configure()
    {
        Post($"/{ResourceName}/{{Name}}/toggle");
#if DEVELOP
        AllowAnonymous();
#else
        Policies(WritePolicy);
#endif
        Summary(s =>
        {
            s.Summary = $"Toggle {ResourceName} enabled status";
            s.Description = $"Enables or disables a {ResourceName} by name.";
        });
    }

    /// <summary>Toggles the schedule's enabled status after verifying existence.</summary>
    public override async Task HandleAsync(ToggleScheduleRequest req, CancellationToken ct)
    {
        
        var existingResult = await _provider.Get(req.Name, ct).ConfigureAwait(false);

        if (!existingResult.HasSucceeded(out var existing))
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(existingResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        if (existing is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(Failure.From(SchedulingAnswerLog<ToggleScheduleEndpointBase<TConfig>>.ToggleScheduleTogglescheduleNotFound(Logger)), HttpContext)).ConfigureAwait(false);
            return;
        }

        // Flips what is stored. The request used to carry the desired value, and the client posts an empty
        // body, so every "toggle" set it to false. Setting an explicit value is the update endpoint's job.
        var updated = UpdateEnabledStatus((TConfig)existing, !existing.IsEnabled);

        var saveResult = await _provider.Update(updated, "Schedule", updated.Implementation, updated.Name, ct).ConfigureAwait(false);
        if (!saveResult.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(saveResult, HttpContext)).ConfigureAwait(false);
            return;
        }

        var detail = MapToDetail(updated);
        await Send.OkAsync(detail, ct).ConfigureAwait(false);
    }

    /// <summary>Updates the enabled status on the configuration. Override to add type-specific behavior.</summary>
    protected virtual TConfig UpdateEnabledStatus(TConfig config, bool isEnabled)
    {
        config.ChangeEnabled(isEnabled);
        return config;
    }

    /// <summary>Maps the saved configuration to a detail DTO. Override for type-specific fields.</summary>
    protected abstract ScheduleDetailDto MapToDetail(TConfig config);
}

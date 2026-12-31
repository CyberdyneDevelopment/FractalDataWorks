using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Scheduling.Endpoints.Logging;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Services.Scheduling.Abstractions.Models;
using Fdw.Services.Settings;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Scheduling.Endpoints;

/// <summary>
/// Generic base endpoint for creating a new schedule configuration.
/// </summary>
/// <remarks>
/// The pipeline arrives as an id the API proxy resolved in its caller's view (FDW-1088). The scheduler has no
/// tenant of its own to look it up in, so it does not look again: it stores the id it was given, and the ETL
/// resolves that id when the schedule fires.
/// </remarks>
/// <typeparam name="TConfig">The concrete schedule configuration type.</typeparam>
public abstract class CreateScheduleEndpointBase<TConfig> : CrudCreateEndpointBase<CreateScheduleRequest, ScheduleDetailDto>
    where TConfig : class, IScheduleImplementationConfiguration
{
    private readonly ScheduleConfigurationProvider _provider;
    private readonly RunRoleAuthority _runRoles;
    private readonly ScheduleRunAsGrants _runAs;
    private readonly Lazy<IEffectiveSettingsProvider> _settings;

    /// <summary>Initializes a new instance of the <see cref="CreateScheduleEndpointBase{TConfig}"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="provider">The schedule configuration provider.</param>
    /// <param name="grants">The role grants the run roles are checked against.</param>
    /// <param name="runGrants">Issues the grant a person states to have the schedule's runs act as them (FDW-6144).</param>
    /// <param name="settings">The settings that hold the defaults of what a create request leaves out (FDW-3580).</param>
    protected CreateScheduleEndpointBase(
        ILogger<CreateScheduleEndpointBase<TConfig>> logger,
        ScheduleConfigurationProvider provider,
        IRoleGrants grants,
        IRunGrants runGrants,
        Lazy<IEffectiveSettingsProvider> settings) : base(logger)
    {
        _provider = provider;
        _runRoles = new RunRoleAuthority(grants);
        _runAs = new ScheduleRunAsGrants(runGrants, grants);
        _settings = settings;
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "schedules";

    /// <summary>Returns the schedule name from the create request.</summary>
    protected override string GetResourceName(CreateScheduleRequest request) => request.Name;

    /// <summary>Checks whether a schedule with the requested name already exists.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExists(CreateScheduleRequest request, CancellationToken ct)
    {
        var existingResult = await _provider.Get(request.Name, ct).ConfigureAwait(false);

        // A read that fails is passed up with its own code, never read as the name being free (FDW-8360).
        return !existingResult.HasSucceeded(out var existing)
            ? existingResult.PassUp<bool>()
            : Result<bool>.Succeeded(existing != null);
    }

    /// <summary>Creates the schedule configuration and persists it via the DataGateway.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<ScheduleDetailDto>> Create(CreateScheduleRequest request, CancellationToken ct)
    {
        // The zone the schedule is evaluated in must be stated and one the server can resolve (FDW-1170, FDW-2059); a missing or bad one is refused before anything is stored.
        var zone = ScheduleTimeZone.Require(request.TimeZoneId, Logger);
        if (!zone.IsSuccess)
        {
            return zone.PassUp<ScheduleDetailDto>();
        }

        // A cron schedule that would never run as stated is refused before anything is stored (FDW-11155).
        if (string.Equals(request.SchedulerType, "Cron", StringComparison.OrdinalIgnoreCase))
        {
            var timetable = CronTimetable.Parse(request.CronExpression, request.TimeZoneId, Logger);
            if (!timetable.IsSuccess)
            {
                return timetable.PassUp<ScheduleDetailDto>();
            }
        }

        // The roles every fire acts with are the creator's choice (FDW-1161), and only roles the creator holds.
        var caller = new ClaimsPrincipalAuthenticationContext(User);
        var roles = await _runRoles.Authorize(caller, request.PipelineName, request.RunRoles, Logger, ct).ConfigureAwait(false);
        if (!roles.HasSucceeded(out var rolesValue))
        {
            return roles.PassUp<ScheduleDetailDto>();
        }

        // A person who states that the runs act as them gives the grant they act under (FDW-6144); the grant is the person's, so the schedule stores only its id.
        var grant = await IssueRunAs(request, caller, rolesValue!, ct).ConfigureAwait(false);
        if (!grant.HasSucceeded(out var grantValue))
        {
            return grant.PassUp<ScheduleDetailDto>();
        }

        var scheduleId = Guid.CreateVersion7();
        var config = CreateConfiguration(request, scheduleId, rolesValue!);
        config.RunGrantId = grantValue?.Id;
        var defaults = await ApplyDefaults(config, request, caller.ActiveTenantId, ct).ConfigureAwait(false);
        if (!defaults.IsSuccess)
        {
            await _runAs.Revoke(config.RunGrantId, ct).ConfigureAwait(false);
            return defaults.PassUp<ScheduleDetailDto>();
        }

        var saveResult = await _provider.Create(config, "Schedule", config.Implementation, config.Name, ct).ConfigureAwait(false);
        if (!saveResult.IsSuccess)
        {
            await _runAs.Revoke(config.RunGrantId, ct).ConfigureAwait(false);
            return saveResult.PassUp<ScheduleDetailDto>();
        }

        return Result<ScheduleDetailDto>.Succeeded(MapToDetail(config, request, scheduleId));
    }

    // The grant the request states, or none when it states none. A new schedule has no grant to remove.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<RunGrant?>> IssueRunAs(CreateScheduleRequest request, IAuthenticationContext caller, IReadOnlyList<string> roles, CancellationToken ct)
    {
        if (request.RunAs is not { } runAs)
        {
            return Result<RunGrant?>.NoValue();
        }

        if (runAs.Remove)
        {
            return Failure.From(ScheduleEndpointLog<CrudCreateEndpointBase<CreateScheduleRequest, ScheduleDetailDto>>.RunAsNothingToRemove(Logger, request.Name));
        }

        var issued = await _runAs.Issue(caller, request.Name, runAs, roles, Logger, ct).ConfigureAwait(false);
        return !issued.HasSucceeded(out var issuedValue) || issuedValue is not { } grant
            ? issued.PassUp<RunGrant?>()
            : Result<RunGrant?>.Succeeded(grant);
    }

    // What a create request leaves out takes the caller's tenant's setting (FDW-3580): whether the schedule runs, and how often and how long
    // apart it retries a failed run, which no request names.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ApplyDefaults(TConfig config, CreateScheduleRequest request, Guid? tenantId, CancellationToken ct)
    {
        var enabled = await InstanceDefault.Resolve(
            request.IsEnabled, _settings, DefaultValueSettings.DefaultScheduleIsEnabled, tenantId, "schedule", request.Name, "IsEnabled", Logger, ct).ConfigureAwait(false);
        if (!enabled.HasSucceeded(out var enabledValue))
        {
            return enabled.PassUp();
        }

        var retries = await InstanceDefault.Resolve<int, CrudCreateEndpointBase<CreateScheduleRequest, ScheduleDetailDto>>(
            null, _settings, DefaultValueSettings.DefaultScheduleMaxRetries, tenantId, "schedule", request.Name, "MaxRetries", Logger, ct).ConfigureAwait(false);
        if (!retries.HasSucceeded(out var retriesValue))
        {
            return retries.PassUp();
        }

        var delay = await InstanceDefault.Resolve<int, CrudCreateEndpointBase<CreateScheduleRequest, ScheduleDetailDto>>(
            null, _settings, DefaultValueSettings.DefaultScheduleRetryDelaySeconds, tenantId, "schedule", request.Name, "RetryDelaySeconds", Logger, ct).ConfigureAwait(false);
        if (!delay.HasSucceeded(out var delayValue))
        {
            return delay.PassUp();
        }

        config.IsEnabled = enabledValue;
        config.MaxRetries = retriesValue;
        config.RetryDelaySeconds = delayValue;
        return Result.Succeeded();
    }

    /// <summary>Builds a concrete schedule configuration from the create request. Override for type-specific fields.</summary>
    protected abstract TConfig CreateConfiguration(CreateScheduleRequest request, Guid scheduleId, IReadOnlyList<string> runRoles);

    /// <summary>Maps the saved configuration to a detail DTO. Override for type-specific fields.</summary>
    protected abstract ScheduleDetailDto MapToDetail(TConfig savedConfig, CreateScheduleRequest request, Guid scheduleId);

    /// <summary>Sends a 201 Created response with the schedule detail.</summary>
    protected override Task SendCreatedResponse(ScheduleDetailDto detail, CancellationToken ct)
    {
        return Send.ResponseAsync(detail, 201, ct);
    }
}

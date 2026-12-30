using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Abstractions.Execution;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Scheduling.Abstractions.Configuration;
using Fdw.Services.Scheduling.Abstractions.Models;
using Fdw.Services.Scheduling.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Scheduling.Endpoints;

/// <summary>
/// Generic base endpoint for updating an existing schedule configuration.
/// </summary>
/// <typeparam name="TConfig">The concrete schedule configuration type.</typeparam>
public abstract class UpdateScheduleEndpointBase<TConfig> : CrudUpdateEndpointBase<UpdateScheduleRequest, ScheduleDetailDto>
    where TConfig : class, IScheduleImplementationConfiguration
{
    private readonly ScheduleConfigurationProvider _provider;
    private readonly ScheduleChangeRights _changeRights;
    private readonly ScheduleRunAsGrants _runAs;

    /// <summary>Initializes a new instance of the <see cref="UpdateScheduleEndpointBase{TConfig}"/> class.</summary>
    protected UpdateScheduleEndpointBase(
        ILogger<UpdateScheduleEndpointBase<TConfig>> logger,
        ScheduleConfigurationProvider provider,
        IRoleGrants grants,
        IRunGrants runGrants) : base(logger)
    {
        _provider = provider;
        _changeRights = new ScheduleChangeRights(runGrants, new RunRoleAuthority(grants));
        _runAs = new ScheduleRunAsGrants(runGrants, grants);
    }

    /// <summary>Gets the resource name used for route and policy generation.</summary>
    protected override string ResourceName => "schedules";

    /// <summary>Returns the schedule name as the resource identifier.</summary>
    protected override string GetResourceIdentifier(UpdateScheduleRequest request) => request.Name;

    /// <summary>Finds the existing schedule to update, returning null if not found.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<ScheduleDetailDto?>> FindForUpdate(UpdateScheduleRequest request, CancellationToken ct)
    {
        var existingResult = await _provider.Get(request.Name, ct).ConfigureAwait(false);

        // A read that fails is passed up with its own code, never answered as not found (FDW-8360).
        if (!existingResult.HasSucceeded(out var existing))
        {
            return existingResult.PassUp<ScheduleDetailDto?>();
        }

        if (existing == null)
        {
            return Result<ScheduleDetailDto?>.NoValue();
        }

        var detail = MapExistingToDetail((TConfig)existing);
        return ((ScheduleDetailDto?)detail) is { } found ? Result<ScheduleDetailDto?>.Succeeded(found) : Result<ScheduleDetailDto?>.NoValue();
    }

    /// <summary>Merges the update request with the existing configuration and persists the changes via the DataGateway.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<ScheduleDetailDto>> Update(UpdateScheduleRequest request, ScheduleDetailDto existing, CancellationToken ct)
    {
        var originalResult = await _provider.Get(request.Name, ct).ConfigureAwait(false);

        if (!originalResult.HasSucceeded(out var original))
        {
            return originalResult.PassUp<ScheduleDetailDto>();
        }

        if (original is null)
        {
            return Failure.From(ScheduleEndpointLog<CrudUpdateEndpointBase<UpdateScheduleRequest, ScheduleDetailDto>>.ScheduleNotFound(Logger, request.Name));
        }

        // A scheduler type other than the stored one is refused, not accepted and ignored (FDW-1171): the type is the implementation
        // the row is saved under, so an update cannot change it. One the body does not state, or states as the stored one, is not judged.
        var type = UpdateScheduleChanges.CheckType(request, original.Implementation, Logger);
        if (!type.IsSuccess)
        {
            return type.PassUp<ScheduleDetailDto>();
        }

        // A zone the server cannot resolve is refused before anything is stored (FDW-1170); one the body does not state is not judged.
        var zone = ScheduleTimeZone.Check(request.TimeZoneId, Logger);
        if (!zone.IsSuccess)
        {
            return zone.PassUp<ScheduleDetailDto>();
        }

        // A changed cron expression is refused before anything is stored (FDW-11155); the one the schedule holds is not judged again.
        var cron = UpdateScheduleChanges.CheckCron(request, original, Logger);
        if (!cron.IsSuccess)
        {
            return cron.PassUp<ScheduleDetailDto>();
        }

        // Judged against the stored schedule before the update is applied to it, and before any grant is issued: what the schedule runs is changed only with rights the
        // caller has (FDW-11056), and stated run roles replace the recorded ones only with roles the caller holds (FDW-1161).
        var rights = await _changeRights.Judge(
            new ClaimsPrincipalAuthenticationContext(User), request, original, Logger, ct).ConfigureAwait(false);
        if (!rights.HasSucceeded(out var roles))
        {
            return rights.PassUp<ScheduleDetailDto>();
        }

        var previousGrant = original.RunGrantId;
        var updatedConfig = MergeUpdate(request, (TConfig)original, roles);

        // The grant a request states replaces the schedule's grant, and a request that removes it ends it (FDW-6144); the previous grant is revoked once the schedule no longer stores it.
        var runAs = await ChangeRunAs(request, updatedConfig, ct).ConfigureAwait(false);
        if (!runAs.IsSuccess)
        {
            return runAs.PassUp<ScheduleDetailDto>();
        }

        var saveResult = await _provider.Update(updatedConfig, "Schedule", updatedConfig.Implementation, updatedConfig.Name, ct).ConfigureAwait(false);
        if (!saveResult.IsSuccess)
        {
            await _runAs.Revoke(updatedConfig.RunGrantId != previousGrant ? updatedConfig.RunGrantId : null, ct).ConfigureAwait(false);
            return saveResult.PassUp<ScheduleDetailDto>();
        }

        await _runAs.Revoke(updatedConfig.RunGrantId != previousGrant ? previousGrant : null, ct).ConfigureAwait(false);

        return Result<ScheduleDetailDto>.Succeeded(MapUpdatedToDetail(updatedConfig, updatedConfig));
    }

    // Changes the grant the schedule stores as the request states: a new grant for the caller replaces it, a removal clears it, and no RunAs leaves it standing.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> ChangeRunAs(UpdateScheduleRequest request, TConfig config, CancellationToken ct)
    {
        if (request.RunAs is not { } runAs)
        {
            return Result.Succeeded();
        }

        if (runAs.Remove)
        {
            if (runAs.Permissions is not null || runAs.ExpiresAt is not null)
            {
                return Failure.From(ScheduleEndpointLog<CrudUpdateEndpointBase<UpdateScheduleRequest, ScheduleDetailDto>>.RunAsRemoveAndStated(Logger, request.Name));
            }

            if (config.RunGrantId is null)
            {
                return Failure.From(ScheduleEndpointLog<CrudUpdateEndpointBase<UpdateScheduleRequest, ScheduleDetailDto>>.RunAsNothingToRemove(Logger, request.Name));
            }

            config.RunGrantId = null;
            return Result.Succeeded();
        }

        var issued = await _runAs.Issue(new ClaimsPrincipalAuthenticationContext(User), request.Name, runAs, config.RunRoleNames, Logger, ct).ConfigureAwait(false);
        if (!issued.HasSucceeded(out var issuedValue) || issuedValue is not { } grant)
        {
            return issued.PassUp();
        }

        config.RunGrantId = grant.Id;
        return Result.Succeeded();
    }

    /// <summary>Maps an existing configuration to a detail DTO for the find phase. Override for type-specific fields.</summary>
    protected abstract ScheduleDetailDto MapExistingToDetail(TConfig config);

    /// <summary>Merges the update request into the existing configuration. Override for type-specific fields.</summary>
    protected abstract TConfig MergeUpdate(UpdateScheduleRequest request, TConfig existing, IReadOnlyList<string>? runRoles);

    /// <summary>Maps the saved updated configuration to a detail DTO. Override for type-specific fields.</summary>
    protected abstract ScheduleDetailDto MapUpdatedToDetail(TConfig savedConfig, TConfig updatedConfig);
}

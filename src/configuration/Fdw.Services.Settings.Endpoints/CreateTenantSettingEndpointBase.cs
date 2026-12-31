using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Settings.Configuration;
using Fdw.Services.Settings.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Settings.Endpoints;

/// <summary>
/// Base endpoint for creating a tenant-level setting override.
/// </summary>
public abstract class CreateTenantSettingEndpointBase : CrudCreateEndpointBase<CreateTenantSettingRequest, TenantSettingSummaryDto>
{
    private readonly ITenantSettingConfigurationProvider _provider;

    /// <summary>Initializes a new instance of the <see cref="CreateTenantSettingEndpointBase"/> class.</summary>
    protected CreateTenantSettingEndpointBase(ILogger<CreateTenantSettingEndpointBase> logger, ITenantSettingConfigurationProvider provider) : base(logger)
    {
        _provider = provider;
    }

    /// <inheritdoc />
    protected override string ResourceName => "settings/tenant";

    /// <inheritdoc />
    protected override string EndpointSummary => "Create a tenant setting override";

    /// <inheritdoc />
    protected override string GetResourceName(CreateTenantSettingRequest request) => request.SettingName;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExists(CreateTenantSettingRequest request, CancellationToken ct)
    {
        var found = await _provider.OwnRow(request.TenantId, request.SettingName, ct).ConfigureAwait(false);

        // A read that failed is passed up with its own failure, never read as "no such setting", so a create does not go ahead on a row that could not be read (FDW-7144).
        return found.HasSucceeded(out var existing)
            ? Result<bool>.Succeeded(existing is not null)
            : found.PassUp<bool>();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<TenantSettingSummaryDto>> Create(CreateTenantSettingRequest request, CancellationToken ct)
    {
        var config = new TenantSettingImplementationConfiguration
        {
            // Why: Save()'s name param is the domain-row lookup key -- an existing row carrying
            // it is the row a save hangs from, and only its absence mints a new one. Left unset
            // (defaults to ""), every create/update resolved the SAME single domain row regardless
            // of tenant or setting name, so a second create silently overwrote the first instead
            // of adding an independent override. TenantId+SettingName together identify a member
            // here (unlike ServerSetting, where SettingName alone is unique).
            Name = $"{request.TenantId}/{request.SettingName}",
            TenantId = request.TenantId,
            SettingName = request.SettingName,
            SettingValue = request.SettingValue,
            IsActive = true
        };

        var saveResult = await _provider.Create(config, "TenantSetting", "TenantSetting", config.Name, ct).ConfigureAwait(false);
        if (!saveResult.IsSuccess)
        {
            return saveResult.PassUp<TenantSettingSummaryDto>();
        }

        SettingsEndpointLog<CrudCreateEndpointBase<CreateTenantSettingRequest, TenantSettingSummaryDto>>.CreatedTenantSetting(Logger, request.SettingName, request.TenantId.ToString());

        var dto = new TenantSettingSummaryDto
        {
            Id = config.Id,
            TenantId = config.TenantId,
            SettingName = config.SettingName,
            SettingValue = config.SettingValue,
            IsActive = config.IsActive
        };

        return Result<TenantSettingSummaryDto>.Succeeded(dto);
    }

    /// <inheritdoc />
    protected override Task SendCreatedResponse(TenantSettingSummaryDto detail, CancellationToken ct)
    {
        return Send.ResponseAsync(detail, 201, ct);
    }
}

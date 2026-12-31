using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Settings.Configuration;
using Fdw.Services.Settings.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Settings.Endpoints;

/// <summary>
/// Base endpoint for updating a tenant-level setting override.
/// </summary>
public abstract class UpdateTenantSettingEndpointBase : CrudUpdateEndpointBase<UpdateTenantSettingRequest, TenantSettingSummaryDto>
{
    private readonly ITenantSettingConfigurationProvider _provider;

    /// <summary>Initializes a new instance of the <see cref="UpdateTenantSettingEndpointBase"/> class.</summary>
    protected UpdateTenantSettingEndpointBase(ILogger<UpdateTenantSettingEndpointBase> logger, ITenantSettingConfigurationProvider provider) : base(logger)
    {
        _provider = provider;
    }

    /// <inheritdoc />
    protected override string ResourceName => "settings/tenant";

    /// <inheritdoc />
    protected override string Route => "/settings/tenant/{TenantId}/{SettingName}";

    /// <inheritdoc />
    protected override string EndpointSummary => "Update a tenant setting override";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(UpdateTenantSettingRequest request)
        => $"{request.TenantId}/{request.SettingName}";

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<TenantSettingSummaryDto?>> FindForUpdate(UpdateTenantSettingRequest request, CancellationToken ct)
    {
        var found = await _provider.OwnRow(request.TenantId, request.SettingName, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var setting))
        {
            return found.PassUp<TenantSettingSummaryDto?>();
        }

        if (setting is null)
        {
            SettingsEndpointLog<CrudUpdateEndpointBase<UpdateTenantSettingRequest, TenantSettingSummaryDto>>.TenantSettingNotFound(Logger, request.SettingName, request.TenantId.ToString());
            return Result<TenantSettingSummaryDto?>.NoValue();
        }

        var dto = new TenantSettingSummaryDto
        {
            Id = setting.Id,
            TenantId = setting.TenantId,
            SettingName = setting.SettingName,
            SettingValue = setting.SettingValue,
            IsActive = setting.IsActive
        };

        return Result<TenantSettingSummaryDto?>.Succeeded(dto);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<TenantSettingSummaryDto>> Update(
        UpdateTenantSettingRequest request,
        TenantSettingSummaryDto existing,
        CancellationToken ct)
    {
        var found = await _provider.OwnRow(request.TenantId, request.SettingName, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var setting))
        {
            return found.PassUp<TenantSettingSummaryDto>();
        }

        if (setting is null)
        {
            return Failure.From(SettingsEndpointLog<CrudUpdateEndpointBase<UpdateTenantSettingRequest, TenantSettingSummaryDto>>.TenantSettingNotFound(Logger, request.SettingName, request.TenantId.ToString()));
        }

        if (request.SettingValue is not null) setting.SettingValue = request.SettingValue;
        if (request.IsActive.HasValue) setting.IsActive = request.IsActive.Value;

        var saveResult = await _provider.Update(setting, "TenantSetting", "TenantSetting", setting.Name, ct).ConfigureAwait(false);
        if (!saveResult.IsSuccess)
        {
            return saveResult.PassUp<TenantSettingSummaryDto>();
        }

        SettingsEndpointLog<CrudUpdateEndpointBase<UpdateTenantSettingRequest, TenantSettingSummaryDto>>.UpdatedTenantSetting(Logger, request.SettingName, request.TenantId.ToString());

        var dto = new TenantSettingSummaryDto
        {
            Id = setting.Id,
            TenantId = setting.TenantId,
            SettingName = setting.SettingName,
            SettingValue = setting.SettingValue,
            IsActive = setting.IsActive
        };

        return Result<TenantSettingSummaryDto>.Succeeded(dto);
    }
}

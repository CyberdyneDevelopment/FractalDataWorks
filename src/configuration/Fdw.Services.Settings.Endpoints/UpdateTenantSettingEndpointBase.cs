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
    protected override async Task<IGenericResult<TenantSettingSummaryDto?>> FindForUpdate(UpdateTenantSettingRequest request, CancellationToken ct)
    {
        var found = await _provider.OwnRow(request.TenantId, request.SettingName, ct).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.ToNewResult<TenantSettingSummaryDto?>();
        }

        var setting = found.Value;

        if (setting is null)
        {
            SettingsEndpointLog.TenantSettingNotFound(Logger, request.SettingName, request.TenantId.ToString());
            return GenericResult<TenantSettingSummaryDto?>.Success(null);
        }

        var dto = new TenantSettingSummaryDto
        {
            Id = setting.Id,
            TenantId = setting.TenantId,
            SettingName = setting.SettingName,
            SettingValue = setting.SettingValue,
            IsActive = setting.IsActive
        };

        return GenericResult<TenantSettingSummaryDto?>.Success(dto);
    }

    /// <inheritdoc />
    protected override async Task<IGenericResult<TenantSettingSummaryDto>> Update(
        UpdateTenantSettingRequest request,
        TenantSettingSummaryDto existing,
        CancellationToken ct)
    {
        var found = await _provider.OwnRow(request.TenantId, request.SettingName, ct).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.ToNewResult<TenantSettingSummaryDto>();
        }

        var setting = found.Value;

        if (setting is null)
        {
            return GenericResult<TenantSettingSummaryDto>.Failure(
                SettingsEndpointLog.TenantSettingNotFound(Logger, request.SettingName, request.TenantId.ToString()));
        }

        if (request.SettingValue is not null) setting.SettingValue = request.SettingValue;
        if (request.IsActive.HasValue) setting.IsActive = request.IsActive.Value;

        var saveResult = await _provider.Update(setting, "TenantSetting", "TenantSetting", setting.Name, ct).ConfigureAwait(false);
        if (saveResult.IsFailure)
        {
            return saveResult.ToNewResult<TenantSettingSummaryDto>();
        }

        SettingsEndpointLog.UpdatedTenantSetting(Logger, request.SettingName, request.TenantId.ToString());

        var dto = new TenantSettingSummaryDto
        {
            Id = setting.Id,
            TenantId = setting.TenantId,
            SettingName = setting.SettingName,
            SettingValue = setting.SettingValue,
            IsActive = setting.IsActive
        };

        return GenericResult<TenantSettingSummaryDto>.Success(dto);
    }
}

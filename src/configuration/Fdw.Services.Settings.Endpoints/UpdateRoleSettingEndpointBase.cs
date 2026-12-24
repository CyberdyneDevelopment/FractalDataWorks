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
/// Base endpoint for updating a role-level setting override.
/// </summary>
public abstract class UpdateRoleSettingEndpointBase : CrudUpdateEndpointBase<UpdateRoleSettingRequest, RoleSettingSummaryDto>
{
    private readonly IRoleSettingConfigurationProvider _provider;

    /// <summary>Initializes a new instance of the <see cref="UpdateRoleSettingEndpointBase"/> class.</summary>
    protected UpdateRoleSettingEndpointBase(ILogger<UpdateRoleSettingEndpointBase> logger, IRoleSettingConfigurationProvider provider) : base(logger)
    {
        _provider = provider;
    }

    /// <inheritdoc />
    protected override string ResourceName => "settings/role";

    /// <inheritdoc />
    protected override string Route => "/settings/role/{TenantId}/{RoleName}/{SettingName}";

    /// <inheritdoc />
    protected override string EndpointSummary => "Update a role setting override";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(UpdateRoleSettingRequest request)
        => $"{request.TenantId}/{request.RoleName}/{request.SettingName}";

    /// <inheritdoc />
    protected override async Task<IGenericResult<RoleSettingSummaryDto?>> FindForUpdate(UpdateRoleSettingRequest request, CancellationToken ct)
    {
        var found = await _provider.OwnRow(request.TenantId, request.RoleName, request.SettingName, ct).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.ToNewResult<RoleSettingSummaryDto?>();
        }

        var setting = found.Value;

        if (setting is null)
        {
            SettingsEndpointLog.RoleSettingNotFound(Logger, request.SettingName, request.RoleName, request.TenantId.ToString());
            return GenericResult<RoleSettingSummaryDto?>.Success(null);
        }

        var dto = new RoleSettingSummaryDto
        {
            Id = setting.Id,
            TenantId = setting.TenantId,
            RoleName = setting.RoleName,
            SettingName = setting.SettingName,
            SettingValue = setting.SettingValue,
            IsActive = setting.IsActive
        };

        return GenericResult<RoleSettingSummaryDto?>.Success(dto);
    }

    /// <inheritdoc />
    protected override async Task<IGenericResult<RoleSettingSummaryDto>> Update(
        UpdateRoleSettingRequest request,
        RoleSettingSummaryDto existing,
        CancellationToken ct)
    {
        var found = await _provider.OwnRow(request.TenantId, request.RoleName, request.SettingName, ct).ConfigureAwait(false);
        if (found.IsFailure)
        {
            return found.ToNewResult<RoleSettingSummaryDto>();
        }

        var setting = found.Value;

        if (setting is null)
        {
            return GenericResult<RoleSettingSummaryDto>.Failure(
                SettingsEndpointLog.RoleSettingNotFound(Logger, request.SettingName, request.RoleName, request.TenantId.ToString()));
        }

        if (request.SettingValue is not null) setting.SettingValue = request.SettingValue;
        if (request.IsActive.HasValue) setting.IsActive = request.IsActive.Value;

        var saveResult = await _provider.Update(setting, "RoleSetting", "RoleSetting", setting.Name, ct).ConfigureAwait(false);
        if (saveResult.IsFailure)
        {
            return saveResult.ToNewResult<RoleSettingSummaryDto>();
        }

        SettingsEndpointLog.UpdatedRoleSetting(Logger, request.SettingName, request.RoleName, request.TenantId.ToString());

        var dto = new RoleSettingSummaryDto
        {
            Id = setting.Id,
            TenantId = setting.TenantId,
            RoleName = setting.RoleName,
            SettingName = setting.SettingName,
            SettingValue = setting.SettingValue,
            IsActive = setting.IsActive
        };

        return GenericResult<RoleSettingSummaryDto>.Success(dto);
    }
}

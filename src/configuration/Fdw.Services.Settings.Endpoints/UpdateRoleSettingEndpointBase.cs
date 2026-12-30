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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<RoleSettingSummaryDto?>> FindForUpdate(UpdateRoleSettingRequest request, CancellationToken ct)
    {
        var found = await _provider.OwnRow(request.TenantId, request.RoleName, request.SettingName, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var setting))
        {
            return found.PassUp<RoleSettingSummaryDto?>();
        }

        if (setting is null)
        {
            SettingsEndpointLog<CrudUpdateEndpointBase<UpdateRoleSettingRequest, RoleSettingSummaryDto>>.RoleSettingNotFound(Logger, request.SettingName, request.RoleName, request.TenantId.ToString());
            return Result<RoleSettingSummaryDto?>.NoValue();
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

        return Result<RoleSettingSummaryDto?>.Succeeded(dto);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<RoleSettingSummaryDto>> Update(
        UpdateRoleSettingRequest request,
        RoleSettingSummaryDto existing,
        CancellationToken ct)
    {
        var found = await _provider.OwnRow(request.TenantId, request.RoleName, request.SettingName, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var setting))
        {
            return found.PassUp<RoleSettingSummaryDto>();
        }

        if (setting is null)
        {
            return Failure.From(SettingsEndpointLog<CrudUpdateEndpointBase<UpdateRoleSettingRequest, RoleSettingSummaryDto>>.RoleSettingNotFound(Logger, request.SettingName, request.RoleName, request.TenantId.ToString()));
        }

        if (request.SettingValue is not null) setting.SettingValue = request.SettingValue;
        if (request.IsActive.HasValue) setting.IsActive = request.IsActive.Value;

        var saveResult = await _provider.Update(setting, "RoleSetting", "RoleSetting", setting.Name, ct).ConfigureAwait(false);
        if (!saveResult.IsSuccess)
        {
            return saveResult.PassUp<RoleSettingSummaryDto>();
        }

        SettingsEndpointLog<CrudUpdateEndpointBase<UpdateRoleSettingRequest, RoleSettingSummaryDto>>.UpdatedRoleSetting(Logger, request.SettingName, request.RoleName, request.TenantId.ToString());

        var dto = new RoleSettingSummaryDto
        {
            Id = setting.Id,
            TenantId = setting.TenantId,
            RoleName = setting.RoleName,
            SettingName = setting.SettingName,
            SettingValue = setting.SettingValue,
            IsActive = setting.IsActive
        };

        return Result<RoleSettingSummaryDto>.Succeeded(dto);
    }
}

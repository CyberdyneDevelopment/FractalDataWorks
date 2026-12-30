using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Settings;
using Fdw.Services.Settings.Configuration;
using Fdw.Services.Settings.Endpoints.Logging;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Settings.Endpoints;

/// <summary>
/// Base endpoint for listing role-level setting overrides.
/// </summary>
public abstract class ListRoleSettingsEndpointBase : CrudListEndpointBase<RoleSettingSummaryDto>
{
    private readonly IRoleSettingConfigurationProvider _provider;

    /// <summary>Initializes a new instance of the <see cref="ListRoleSettingsEndpointBase"/> class.</summary>
    protected ListRoleSettingsEndpointBase(ILogger<ListRoleSettingsEndpointBase> logger, IRoleSettingConfigurationProvider provider) : base(logger)
    {
        _provider = provider;
    }

    /// <inheritdoc />
    protected override string ResourceName => "settings/role";

    /// <inheritdoc />
    protected override string EndpointSummary => "List role setting overrides";

    /// <inheritdoc />
    protected override string EndpointDescription => "Returns all role-level setting overrides.";

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<List<RoleSettingSummaryDto>>> LoadItems(CancellationToken ct)
    {
        SettingsEndpointLog<CrudListEndpointBase<RoleSettingSummaryDto>>.ListingRoleSettings(Logger, "all", "all");

        var allResult = await _provider.Get(ct).ConfigureAwait(false);
        if (!allResult.HasSucceeded(out var all) || all is null)
        {
            return allResult.PassUp<List<RoleSettingSummaryDto>>();
        }

        var items = all
            .Select(s => new RoleSettingSummaryDto
            {
                Id = s.Id,
                TenantId = s.TenantId,
                RoleName = s.RoleName,
                SettingName = s.SettingName,
                SettingValue = s.SettingValue,
                IsActive = s.IsActive
            })
            .ToList();

        return Result<List<RoleSettingSummaryDto>>.Succeeded(items);
    }
}

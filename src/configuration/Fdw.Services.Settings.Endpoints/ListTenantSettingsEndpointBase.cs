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
/// Base endpoint for listing tenant-level setting overrides.
/// </summary>
public abstract class ListTenantSettingsEndpointBase : CrudListEndpointBase<TenantSettingSummaryDto>
{
    private readonly ITenantSettingConfigurationProvider _provider;

    /// <summary>Initializes a new instance of the <see cref="ListTenantSettingsEndpointBase"/> class.</summary>
    protected ListTenantSettingsEndpointBase(ILogger<ListTenantSettingsEndpointBase> logger, ITenantSettingConfigurationProvider provider) : base(logger)
    {
        _provider = provider;
    }

    /// <inheritdoc />
    protected override string ResourceName => "settings/tenant";

    /// <inheritdoc />
    protected override string EndpointSummary => "List tenant setting overrides";

    /// <inheritdoc />
    protected override string EndpointDescription => "Returns all tenant-level setting overrides.";

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<List<TenantSettingSummaryDto>>> LoadItems(CancellationToken ct)
    {
        SettingsEndpointLog<CrudListEndpointBase<TenantSettingSummaryDto>>.ListingTenantSettings(Logger, "all");

        var allResult = await _provider.Get(ct).ConfigureAwait(false);
        if (!allResult.HasSucceeded(out var all) || all is null)
        {
            return allResult.PassUp<List<TenantSettingSummaryDto>>();
        }

        var items = all
            .Select(s => new TenantSettingSummaryDto
            {
                Id = s.Id,
                TenantId = s.TenantId,
                SettingName = s.SettingName,
                SettingValue = s.SettingValue,
                IsActive = s.IsActive
            })
            .ToList();

        return Result<List<TenantSettingSummaryDto>>.Succeeded(items);
    }
}

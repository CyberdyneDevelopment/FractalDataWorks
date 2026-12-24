using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Settings.Configuration;

namespace Fdw.Services.Settings;

/// <summary>
/// Reads of one tenant's or role's own row of a setting. The row is found by its fields, and no other row is read.
/// A success with no value means there is no row; a read that fails is that read's failure.
/// </summary>
public static class OwnSettingRows
{
    /// <summary>Reads the tenant's own row of the setting.</summary>
    /// <param name="provider">The tenant settings.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="settingName">The setting.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The row, no value where there is none, or the failure of the read.</returns>
    public static async Task<IGenericResult<ITenantSettingImplementationConfiguration?>> OwnRow(
        this ITenantSettingConfigurationProvider provider, Guid tenantId, string settingName, CancellationToken cancellationToken = default)
    {
        var read = await SettingRecords.Holding(
            provider, provider, provider,
            [
                SettingRecords.Equal(nameof(ITenantSettingImplementationConfiguration.TenantId), tenantId),
                SettingRecords.Equal(nameof(ITenantSettingImplementationConfiguration.SettingName), settingName),
            ],
            1, cancellationToken).ConfigureAwait(false);
        return read.IsSuccess && read.Value is { } rows
            ? GenericResult<ITenantSettingImplementationConfiguration?>.Success(rows.Count > 0 ? rows[0] : null)
            : read.ToNewResult<ITenantSettingImplementationConfiguration?>();
    }

    /// <summary>Reads the role's own row of the setting in a tenant.</summary>
    /// <param name="provider">The role settings.</param>
    /// <param name="tenantId">The tenant.</param>
    /// <param name="roleName">The role.</param>
    /// <param name="settingName">The setting.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The row, no value where there is none, or the failure of the read.</returns>
    public static async Task<IGenericResult<IRoleSettingImplementationConfiguration?>> OwnRow(
        this IRoleSettingConfigurationProvider provider, Guid tenantId, string roleName, string settingName, CancellationToken cancellationToken = default)
    {
        var read = await SettingRecords.Holding(
            provider, provider, provider,
            [
                SettingRecords.Equal(nameof(IRoleSettingImplementationConfiguration.TenantId), tenantId),
                SettingRecords.Equal(nameof(IRoleSettingImplementationConfiguration.RoleName), roleName),
                SettingRecords.Equal(nameof(IRoleSettingImplementationConfiguration.SettingName), settingName),
            ],
            1, cancellationToken).ConfigureAwait(false);
        return read.IsSuccess && read.Value is { } rows
            ? GenericResult<IRoleSettingImplementationConfiguration?>.Success(rows.Count > 0 ? rows[0] : null)
            : read.ToNewResult<IRoleSettingImplementationConfiguration?>();
    }
}

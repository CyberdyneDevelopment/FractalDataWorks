using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Settings;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The settings of RunLimitsInForce.feature (FDW-9639): the two run limits as a scenario states them, which it may change between passes, and how many
/// times they were read. A limit the scenario states no value for is answered as stated by no one.
/// </summary>
internal sealed class RunLimitSettings : IEffectiveSettingsProvider
{
    private int _reads;

    /// <summary>Gets or sets the server limit the settings state, or none.</summary>
    public int? ServerLimit { get; set; }

    /// <summary>Gets or sets the tenant limit the settings state, or none.</summary>
    public int? TenantLimit { get; set; }

    /// <summary>Gets how many times a limit was read.</summary>
    public int Reads => Volatile.Read(ref _reads);

    /// <inheritdoc />
    public IGenericResult<StatedSetting<T>> Read<T>(string settingName, Guid? tenantId = null, string? roleName = null)
    {
        Interlocked.Increment(ref _reads);
        var stated = string.Equals(settingName, SettingDefinitions.MaxConcurrentPipelineRunsPerServer, StringComparison.Ordinal) ? ServerLimit
            : string.Equals(settingName, SettingDefinitions.MaxConcurrentPipelineRunsPerTenant, StringComparison.Ordinal) ? TenantLimit
            : null;
        return GenericResult<StatedSetting<T>>.Success(stated is { } limit ? StatedSetting<T>.Of((T)(object)limit) : StatedSetting<T>.Nothing);
    }

    /// <inheritdoc />
    public Task<IGenericResult<StatedSetting<T>>> Read<T>(string settingName, Guid? tenantId, string? roleName, CancellationToken cancellationToken = default)
        => Task.FromResult(Read<T>(settingName, tenantId, roleName));
}

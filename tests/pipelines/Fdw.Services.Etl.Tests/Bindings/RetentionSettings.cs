using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Settings;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>The settings of RunSettingsOnce.feature (FDW-9639): the stream retention a scenario states, or none, and how many times any setting was read.</summary>
internal sealed class RetentionSettings : IEffectiveSettingsProvider
{
    private int _reads;

    /// <summary>Gets or sets the retention in seconds the settings state, or none.</summary>
    public int? RetentionSeconds { get; set; }

    /// <summary>Gets how many times a setting was read.</summary>
    public int Reads => Volatile.Read(ref _reads);

    /// <inheritdoc />
    public Task<Result<StatedSetting<T>>> Read<T>(string settingName, Guid? tenantId = null, string? roleName = null, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _reads);
        return Task.FromResult(Result<StatedSetting<T>>.Succeeded(
            string.Equals(settingName, SettingDefinitions.RunStreamRetentionSeconds, StringComparison.Ordinal) && RetentionSeconds is { } seconds
                ? StatedSetting<T>.Of((T)(object)seconds)
                : StatedSetting<T>.Nothing));
    }
}

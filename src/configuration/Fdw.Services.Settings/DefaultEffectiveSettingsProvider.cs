using System;
using System.ComponentModel;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Settings.Configuration;
using Fdw.Services.Settings.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Settings;

/// <summary>
/// Default implementation of <see cref="IEffectiveSettingsProvider"/> that resolves settings
/// through the layered hierarchy: Server -> Tenant -> Role, with numeric clamping.
/// </summary>
public sealed class DefaultEffectiveSettingsProvider : IEffectiveSettingsProvider
{
    private readonly IServerSettingConfigurationProvider _server;
    private readonly ITenantSettingConfigurationProvider _tenant;
    private readonly IRoleSettingConfigurationProvider _role;
    private readonly ILogger<DefaultEffectiveSettingsProvider> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultEffectiveSettingsProvider"/> class.
    /// </summary>
    public DefaultEffectiveSettingsProvider(
        IServerSettingConfigurationProvider server,
        ITenantSettingConfigurationProvider tenant,
        IRoleSettingConfigurationProvider role,
        ILogger<DefaultEffectiveSettingsProvider>? logger)
    {
        _server = server;
        _tenant = tenant;
        _role = role;
        _logger = logger ?? NullLogger<DefaultEffectiveSettingsProvider>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<StatedSetting<T>>> Read<T>(string settingName, Guid? tenantId = null, string? roleName = null, CancellationToken cancellationToken = default)
    {
        var resolved = await Resolve(settingName, tenantId, roleName, cancellationToken).ConfigureAwait(false);
        if (!resolved.HasSucceeded(out var resolvedValue) || resolvedValue is not { } found)
        {
            return resolved.PassUp<StatedSetting<T>>();
        }

        if (found.Server is not { } server)
        {
            return Result<StatedSetting<T>>.Succeeded(StatedSetting<T>.Nothing);
        }

        var converted = Convert<T>(settingName, ClampIfNumeric(settingName, found.Value, server));
        return !converted.HasSucceeded(out var convertedValue) || convertedValue is not { } value
            ? converted.PassUp<StatedSetting<T>>()
            : Result<StatedSetting<T>>.Succeeded(StatedSetting<T>.Of(value.Value));
    }

    // What the levels state: the server's active row and the value in force, or no row. A read that fails fails the answer; a level that holds a record with no
    // value row is a failure too, so neither is taken for a level that states nothing (FDW-8119).
    private sealed record Resolved(string Value, IServerSettingImplementationConfiguration? Server);

    // The one answer of a conversion, boxed so a value type that is its own default is still an answer.
    private sealed record Converted<T>(T Value);

#pragma warning disable FDW007 // Why: Sequential layered resolution (server -> tenant -> role) is inherently branchy but straightforward
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Resolved>> Resolve(string settingName, Guid? tenantId, string? roleName, CancellationToken cancellationToken)
    {
        var serverRead = await _server.Get(settingName, cancellationToken).ConfigureAwait(false);
        if (!serverRead.HasSucceeded(out var serverReadValue))
        {
            return serverRead.PassUp<Resolved>();
        }

        var serverSetting = serverReadValue;
        if (serverSetting is null)
        {
            var none = await SettingRecords.RequireNone(_server, settingName, _logger, cancellationToken).ConfigureAwait(false);
            if (!none.IsSuccess)
            {
                return none.PassUp<Resolved>();
            }
        }

        if (serverSetting is null || !serverSetting.IsActive)
        {
            SettingsLog<DefaultEffectiveSettingsProvider>.ServerSettingNotFound(_logger, settingName);
            return Result<Resolved>.Succeeded(new Resolved(string.Empty, null));
        }

        var effectiveValue = serverSetting.SettingValue;
        SettingsLog<DefaultEffectiveSettingsProvider>.SettingResolvedAtServerLevel(_logger, settingName, effectiveValue);

        // Why: a lock held by a level binds every level below it (FDW-1579), so a locked server value is the value for every tenant and role.
        if (tenantId.HasValue && !serverSetting.IsLocked)
        {
            var tenantLevel = await ReadTenant(settingName, tenantId.Value, effectiveValue, cancellationToken).ConfigureAwait(false);
            if (!tenantLevel.HasSucceeded(out var tenantLevelValue) || tenantLevelValue is not { } tenant)
            {
                return tenantLevel.PassUp<Resolved>();
            }

            effectiveValue = tenant.Value;
            if (roleName is not null && !tenant.Locked)
            {
                var roleLevel = await ReadRole(settingName, tenantId.Value, roleName, effectiveValue, cancellationToken).ConfigureAwait(false);
                if (!roleLevel.HasSucceeded(out var roleLevelValue) || roleLevelValue is not { } role)
                {
                    return roleLevel.PassUp<Resolved>();
                }

                effectiveValue = role.Value;
            }
        }

        return Result<Resolved>.Succeeded(new Resolved(effectiveValue, serverSetting));
    }

    private sealed record Level(string Value, bool Locked);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Level>> ReadTenant(string settingName, Guid tenantId, string inherited, CancellationToken cancellationToken)
    {
        var read = await _tenant.OwnRow(tenantId, settingName, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var own))
        {
            return read.PassUp<Level>();
        }

        if (own is null)
        {
            var none = await SettingRecords.RequireNone(_tenant, string.Concat(tenantId.ToString("D", CultureInfo.InvariantCulture), "/", settingName), _logger, cancellationToken)
                .ConfigureAwait(false);
            return !none.IsSuccess ? none.PassUp<Level>() : Result<Level>.Succeeded(new Level(inherited, false));
        }

        if (!own.IsActive)
        {
            return Result<Level>.Succeeded(new Level(inherited, false));
        }

        SettingsLog<DefaultEffectiveSettingsProvider>.SettingOverriddenAtTenantLevel(_logger, settingName, tenantId.ToString());
        return Result<Level>.Succeeded(new Level(own.SettingValue, own.IsLocked));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Level>> ReadRole(string settingName, Guid tenantId, string roleName, string inherited, CancellationToken cancellationToken)
    {
        var read = await _role.OwnRow(tenantId, roleName, settingName, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var own))
        {
            return read.PassUp<Level>();
        }

        if (own is null)
        {
            var name = string.Concat(tenantId.ToString("D", CultureInfo.InvariantCulture), "/", roleName, "/", settingName);
            var none = await SettingRecords.RequireNone(_role, name, _logger, cancellationToken).ConfigureAwait(false);
            return !none.IsSuccess ? none.PassUp<Level>() : Result<Level>.Succeeded(new Level(inherited, false));
        }

        if (!own.IsActive)
        {
            return Result<Level>.Succeeded(new Level(inherited, false));
        }

        SettingsLog<DefaultEffectiveSettingsProvider>.SettingOverriddenAtRoleLevel(_logger, settingName, roleName, tenantId.ToString());
        return Result<Level>.Succeeded(new Level(own.SettingValue, false));
    }
#pragma warning restore FDW007

    private string ClampIfNumeric(
        string settingName,
        string value,
        IServerSettingImplementationConfiguration serverSetting)
    {
        if (serverSetting.MinValue is null && serverSetting.MaxValue is null)
        {
            return value;
        }

        if (!IsNumericDataType(serverSetting.DataType))
        {
            return value;
        }

        if (!decimal.TryParse(value, NumberStyles.Any, CultureInfo.InvariantCulture, out var numericValue))
        {
            return value;
        }

        var clamped = numericValue;

        if (serverSetting.MinValue is not null
            && decimal.TryParse(serverSetting.MinValue, NumberStyles.Any, CultureInfo.InvariantCulture, out var min)
            && clamped < min)
        {
            clamped = min;
            var clampedStr = clamped.ToString(CultureInfo.InvariantCulture);
            SettingsLog<DefaultEffectiveSettingsProvider>.SettingClampedToMin(_logger, settingName, value, clampedStr, serverSetting.MinValue);
        }

        if (serverSetting.MaxValue is not null
            && decimal.TryParse(serverSetting.MaxValue, NumberStyles.Any, CultureInfo.InvariantCulture, out var max)
            && clamped > max)
        {
            clamped = max;
            var clampedStr = clamped.ToString(CultureInfo.InvariantCulture);
            SettingsLog<DefaultEffectiveSettingsProvider>.SettingClampedToMax(_logger, settingName, value, clampedStr, serverSetting.MaxValue);
        }

        if (clamped != numericValue)
        {
            return clamped.ToString(CultureInfo.InvariantCulture);
        }

        return value;
    }

    // The value as the type, or the failure that says it cannot be: a stored value that does not convert is not "not stated" and is not the type's default.
    [ReturnsResultCodeRange(91000, 91001)]
    private Result<Converted<T>> Convert<T>(string settingName, string value)
    {
        try
        {
            var targetType = typeof(T);
            var nullableUnderlying = Nullable.GetUnderlyingType(targetType);
            var underlyingType = nullableUnderlying is not null ? nullableUnderlying : targetType;

            if (underlyingType == typeof(string))
            {
                return Result<Converted<T>>.Succeeded(new Converted<T>((T)(object)value));
            }

            var converter = TypeDescriptor.GetConverter(underlyingType);
            if (converter.CanConvertFrom(typeof(string)) && converter.ConvertFromInvariantString(value) is { } converted)
            {
                return Result<Converted<T>>.Succeeded(new Converted<T>((T)converted));
            }

            return Failure.From(SettingsLog<DefaultEffectiveSettingsProvider>.SettingConversionFailed(_logger, settingName, value, targetType.Name));
        }
        catch (Exception ex) when (ex is NotSupportedException or FormatException or ArgumentException or OverflowException)
        {
            return Failure.From(SettingsLog<DefaultEffectiveSettingsProvider>.SettingConversionException(_logger, ex, settingName, value, typeof(T).Name, ex.Message));
        }
    }

    private static bool IsNumericDataType(string dataType)
    {
        return string.Equals(dataType, "Int32", StringComparison.OrdinalIgnoreCase)
               || string.Equals(dataType, "Int64", StringComparison.OrdinalIgnoreCase)
               || string.Equals(dataType, "Decimal", StringComparison.OrdinalIgnoreCase)
               || string.Equals(dataType, "Double", StringComparison.OrdinalIgnoreCase)
               || string.Equals(dataType, "Single", StringComparison.OrdinalIgnoreCase)
               || string.Equals(dataType, "Float", StringComparison.OrdinalIgnoreCase);
    }
}

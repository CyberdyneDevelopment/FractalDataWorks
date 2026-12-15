using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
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
#pragma warning disable VSTHRD002 // Why: Read<T> is a 1.x member of the public interface kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers use the overload that takes a CancellationToken (FDW-9091).
    public IGenericResult<StatedSetting<T>> Read<T>(string settingName, Guid? tenantId = null, string? roleName = null)
        => Read<T>(settingName, tenantId, roleName, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <inheritdoc/>
    public async Task<IGenericResult<StatedSetting<T>>> Read<T>(string settingName, Guid? tenantId, string? roleName, CancellationToken cancellationToken = default)
    {
        var resolved = await Resolve(settingName, tenantId, roleName, cancellationToken).ConfigureAwait(false);
        if (resolved.IsFailure || resolved.Value is not { } found)
        {
            return resolved.ToNewResult<StatedSetting<T>>();
        }

        if (found.Server is not { } server)
        {
            return GenericResult<StatedSetting<T>>.Success(StatedSetting<T>.Nothing);
        }

        var converted = Convert<T>(settingName, ClampIfNumeric(settingName, found.Value, server));
        return converted.IsFailure || converted.Value is not { } value
            ? converted.ToNewResult<StatedSetting<T>>()
            : GenericResult<StatedSetting<T>>.Success(StatedSetting<T>.Of(value.Value));
    }

    // What the levels state: the server's active row and the value in force, or no row. A read that fails fails the answer; a level that holds a record with no
    // value row is a failure too, so neither is taken for a level that states nothing (FDW-8119).
    private sealed record Resolved(string Value, IServerSettingImplementationConfiguration? Server);

    // The one answer of a conversion, boxed so a value type that is its own default is still an answer.
    private sealed record Converted<T>(T Value);

#pragma warning disable FDW007 // Why: Sequential layered resolution (server -> tenant -> role) is inherently branchy but straightforward
    private async Task<IGenericResult<Resolved>> Resolve(string settingName, Guid? tenantId, string? roleName, CancellationToken cancellationToken)
    {
        var serverRead = await _server.Get(settingName, cancellationToken).ConfigureAwait(false);
        if (serverRead.IsFailure)
        {
            return serverRead.ToNewResult<Resolved>();
        }

        var serverSetting = serverRead.Value;
        if (serverSetting is null)
        {
            var none = await SettingRecords.RequireNone(_server, settingName, _logger, cancellationToken).ConfigureAwait(false);
            if (none.IsFailure)
            {
                return none.ToNewResult<Resolved>();
            }
        }

        if (serverSetting is null || !serverSetting.IsActive)
        {
            SettingsLog.ServerSettingNotFound(_logger, settingName);
            return GenericResult<Resolved>.Success(new Resolved(string.Empty, null));
        }

        var effectiveValue = serverSetting.SettingValue;
        SettingsLog.SettingResolvedAtServerLevel(_logger, settingName, effectiveValue);

        // Why: a lock held by a level binds every level below it (FDW-1579), so a locked server value is the value for every tenant and role.
        if (tenantId.HasValue && !serverSetting.IsLocked)
        {
            var tenantLevel = await ReadTenant(settingName, tenantId.Value, effectiveValue, cancellationToken).ConfigureAwait(false);
            if (tenantLevel.IsFailure || tenantLevel.Value is not { } tenant)
            {
                return tenantLevel.ToNewResult<Resolved>();
            }

            effectiveValue = tenant.Value;
            if (roleName is not null && !tenant.Locked)
            {
                var roleLevel = await ReadRole(settingName, tenantId.Value, roleName, effectiveValue, cancellationToken).ConfigureAwait(false);
                if (roleLevel.IsFailure || roleLevel.Value is not { } role)
                {
                    return roleLevel.ToNewResult<Resolved>();
                }

                effectiveValue = role.Value;
            }
        }

        return GenericResult<Resolved>.Success(new Resolved(effectiveValue, serverSetting));
    }

    private sealed record Level(string Value, bool Locked);

    private async Task<IGenericResult<Level>> ReadTenant(string settingName, Guid tenantId, string inherited, CancellationToken cancellationToken)
    {
        var read = await _tenant.Get(cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } rows)
        {
            return read.ToNewResult<Level>();
        }

        var own = rows.FirstOrDefault(row => row.TenantId == tenantId && string.Equals(row.SettingName, settingName, StringComparison.OrdinalIgnoreCase));
        if (own is null)
        {
            var none = await SettingRecords.RequireNone(_tenant, string.Concat(tenantId.ToString("D", CultureInfo.InvariantCulture), "/", settingName), _logger, cancellationToken)
                .ConfigureAwait(false);
            return none.IsFailure ? none.ToNewResult<Level>() : GenericResult<Level>.Success(new Level(inherited, false));
        }

        if (!own.IsActive)
        {
            return GenericResult<Level>.Success(new Level(inherited, false));
        }

        SettingsLog.SettingOverriddenAtTenantLevel(_logger, settingName, tenantId.ToString());
        return GenericResult<Level>.Success(new Level(own.SettingValue, own.IsLocked));
    }

    private async Task<IGenericResult<Level>> ReadRole(string settingName, Guid tenantId, string roleName, string inherited, CancellationToken cancellationToken)
    {
        var read = await _role.Get(cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } rows)
        {
            return read.ToNewResult<Level>();
        }

        var own = rows.FirstOrDefault(row =>
            row.TenantId == tenantId
            && string.Equals(row.RoleName, roleName, StringComparison.OrdinalIgnoreCase)
            && string.Equals(row.SettingName, settingName, StringComparison.OrdinalIgnoreCase));
        if (own is null)
        {
            var name = string.Concat(tenantId.ToString("D", CultureInfo.InvariantCulture), "/", roleName, "/", settingName);
            var none = await SettingRecords.RequireNone(_role, name, _logger, cancellationToken).ConfigureAwait(false);
            return none.IsFailure ? none.ToNewResult<Level>() : GenericResult<Level>.Success(new Level(inherited, false));
        }

        if (!own.IsActive)
        {
            return GenericResult<Level>.Success(new Level(inherited, false));
        }

        SettingsLog.SettingOverriddenAtRoleLevel(_logger, settingName, roleName, tenantId.ToString());
        return GenericResult<Level>.Success(new Level(own.SettingValue, false));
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
            SettingsLog.SettingClampedToMin(_logger, settingName, value, clampedStr, serverSetting.MinValue);
        }

        if (serverSetting.MaxValue is not null
            && decimal.TryParse(serverSetting.MaxValue, NumberStyles.Any, CultureInfo.InvariantCulture, out var max)
            && clamped > max)
        {
            clamped = max;
            var clampedStr = clamped.ToString(CultureInfo.InvariantCulture);
            SettingsLog.SettingClampedToMax(_logger, settingName, value, clampedStr, serverSetting.MaxValue);
        }

        if (clamped != numericValue)
        {
            return clamped.ToString(CultureInfo.InvariantCulture);
        }

        return value;
    }

    // The value as the type, or the failure that says it cannot be: a stored value that does not convert is not "not stated" and is not the type's default.
    private IGenericResult<Converted<T>> Convert<T>(string settingName, string value)
    {
        try
        {
            var targetType = typeof(T);
            var nullableUnderlying = Nullable.GetUnderlyingType(targetType);
            var underlyingType = nullableUnderlying is not null ? nullableUnderlying : targetType;

            if (underlyingType == typeof(string))
            {
                return GenericResult<Converted<T>>.Success(new Converted<T>((T)(object)value));
            }

            var converter = TypeDescriptor.GetConverter(underlyingType);
            if (converter.CanConvertFrom(typeof(string)) && converter.ConvertFromInvariantString(value) is { } converted)
            {
                return GenericResult<Converted<T>>.Success(new Converted<T>((T)converted));
            }

            return GenericResult<Converted<T>>.Failure(SettingsLog.SettingConversionFailed(_logger, settingName, value, targetType.Name));
        }
        catch (Exception ex) when (ex is NotSupportedException or FormatException or ArgumentException or OverflowException)
        {
            return GenericResult<Converted<T>>.Failure(SettingsLog.SettingConversionException(_logger, ex, settingName, value, typeof(T).Name, ex.Message));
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

using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Settings;

/// <summary>
/// Provides effective setting values resolved through the layered settings hierarchy:
/// Server (default) → Tenant (override) → Role (override).
/// </summary>
/// <remarks>
/// Numeric values are clamped to MinValue/MaxValue defined on the server setting when applicable.
/// Settings are read through the settings domain providers, which the gateway caches; <c>Read</c> awaits those reads and passes its caller's token to each.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IEffectiveSettingsProvider
{
    /// <summary>
    /// Reads the effective value of a setting, resolved through the layered hierarchy (FDW-8119).
    /// </summary>
    /// <typeparam name="T">The expected value type.</typeparam>
    /// <param name="settingName">The setting name to resolve.</param>
    /// <param name="tenantId">Optional tenant ID for tenant-level override lookup.</param>
    /// <param name="roleName">Optional role name for role-level override lookup.</param>
    /// <param name="cancellationToken">Ends the read at the store read it reaches, which answers the cancel in its own way (a failure result or an <see cref="OperationCanceledException"/>); a cancelled read never answers a value.</param>
    /// <returns>
    /// A failure when the setting could not be read: a read of the server, tenant or role rows failed (that read's own failure, a cancel staying a cancel),
    /// a record of the setting has no value row, or the stored value does not convert to <typeparamref name="T"/>. Otherwise the answer of a read that
    /// succeeded: the resolved and optionally clamped value, or that no active server setting of that name states one. No value stands in for a failure.
    /// </returns>
    /// <remarks>
    /// Replaces <c>GetEffectiveValue</c> and <c>TryGetEffectiveValue</c>, which answered the type's default or false when a read failed, so a tenant
    /// that locked a setting down was given the platform's looser value while its read failed. A caller decides what a setting nobody states means (an
    /// error, the value its host declared, no limit); this tells it only whether one is stated, and whether the read could be made.
    /// <para>There is no form that blocks (FDW-9110): a caller that cannot await reads its settings where it can, a host's in a hosted service's start.</para>
    /// </remarks>
    Task<Result<StatedSetting<T>>> Read<T>(string settingName, Guid? tenantId = null, string? roleName = null, CancellationToken cancellationToken = default);
}

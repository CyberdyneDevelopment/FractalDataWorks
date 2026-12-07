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
/// Settings are read through the settings domain providers, which the gateway caches; the overload of <c>Read</c> that takes a <see cref="CancellationToken"/> awaits those reads and passes its caller's token to each.
/// </remarks>
public interface IEffectiveSettingsProvider
{
    /// <summary>
    /// Reads the effective value of a setting, resolved through the layered hierarchy (FDW-8119).
    /// </summary>
    /// <typeparam name="T">The expected value type.</typeparam>
    /// <param name="settingName">The setting name to resolve.</param>
    /// <param name="tenantId">Optional tenant ID for tenant-level override lookup.</param>
    /// <param name="roleName">Optional role name for role-level override lookup.</param>
    /// <returns>
    /// A failure when the setting could not be read: a read of the server, tenant or role rows failed (that read's own failure, a cancel staying a cancel),
    /// a record of the setting has no value row, or the stored value does not convert to <typeparamref name="T"/>. Otherwise the answer of a read that
    /// succeeded: the resolved and optionally clamped value, or that no active server setting of that name states one. No value stands in for a failure.
    /// </returns>
    /// <remarks>
    /// Replaces <c>GetEffectiveValue</c> and <c>TryGetEffectiveValue</c>, which answered the type's default or false when a read failed, so a tenant
    /// that locked a setting down was given the platform's looser value while its read failed. A caller decides what a setting nobody states means (an
    /// error, the value its host declared, no limit); this tells it only whether one is stated, and whether the read could be made.
    /// <para>This member blocks a thread on the configuration store: call the overload that takes a <see cref="CancellationToken"/> and await it. This one stays in 1.x for consumers and is removed in 2.0 (FDW-9110).</para>
    /// </remarks>
    IGenericResult<StatedSetting<T>> Read<T>(string settingName, Guid? tenantId = null, string? roleName = null);

    /// <summary>
    /// Reads the effective value of a setting as the synchronous overload does, awaiting the configuration reads and passing the caller's token to each of them (FDW-9091).
    /// </summary>
    /// <typeparam name="T">The expected value type.</typeparam>
    /// <param name="settingName">The setting name to resolve.</param>
    /// <param name="tenantId">The tenant ID for tenant-level override lookup, or null for none; stated by every call.</param>
    /// <param name="roleName">The role name for role-level override lookup, or null for none; stated by every call.</param>
    /// <param name="cancellationToken">Ends the read at the store read it reaches, which answers the cancel in its own way (a failure result or an <see cref="OperationCanceledException"/>); a cancelled read never answers a value.</param>
    /// <returns>The same answer as the synchronous overload.</returns>
    /// <remarks>
    /// A caller on a request, hosted-service or pipeline path awaits this. Why an overload and not a name with an <c>Async</c> suffix: FDW001 refuses the suffix, and a
    /// member that awaits is told from its synchronous sibling by the <see cref="CancellationToken"/> parameter, as <c>IRecordSource.Read</c> is. The synchronous
    /// overload blocks a thread on the configuration store and is removed in 2.0 (FDW-9110). An implementer adds this member and answers it as it answers the
    /// synchronous overload.
    /// <para>
    /// Why <paramref name="tenantId"/> and <paramref name="roleName"/> have no defaults here (r839, CS0121): with them, a call of one or two arguments fills a default
    /// in both overloads and is ambiguous, so a 1.8.0 call of the synchronous member stopped compiling. Without them, a call of one or two arguments can only be the
    /// synchronous member, a call of three prefers it (it needs no default filled), and only a call that states the token, as the fourth argument or by name beside
    /// all three others, is this one: <c>Read&lt;T&gt;(name, null, null, cancellationToken)</c>.
    /// </para>
    /// </remarks>
    Task<IGenericResult<StatedSetting<T>>> Read<T>(string settingName, Guid? tenantId, string? roleName, CancellationToken cancellationToken = default);
}

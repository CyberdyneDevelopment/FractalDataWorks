using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Settings.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Settings;

/// <summary>
/// Gives a value its default from configuration (FDW-3580): the value the caller states, else the effective setting that holds the default,
/// read through the settings provider for the caller's tenant so the tenant, organization and workspace scope chain applies. No value is
/// assumed in code, so one that has neither is a failure naming the owner, the field and the setting.
/// </summary>
/// <remarks>
/// Mike, 2026-11-04: "I don't care what you set the default to as long as it is in configuration and not hardcoded", and "it should probably be
/// set in the configuration provider somehow so you don't have scope issues". A create path calls this for each value its request may leave
/// out, so the stored row always states the value it was given.
/// </remarks>
public static class InstanceDefault
{
    /// <summary>
    /// The 1.8.0 synchronous form of <c>Resolve</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public static IGenericResult<T> Resolve<T>(T? stated, Lazy<IEffectiveSettingsProvider>? settings, string setting, Guid? tenantId, string ownerKind, string ownerName, string field, ILogger logger) where T : struct
        => Resolve<T>(stated, settings, setting, tenantId, ownerKind, ownerName, field, logger, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>Resolves a value type.</summary>
    /// <typeparam name="T">The value's type, as the setting's value reads.</typeparam>
    /// <param name="stated">The value the caller states, or <see langword="null"/> when it states none.</param>
    /// <param name="settings">The host's settings; <see langword="null"/> in a host that registers no settings.</param>
    /// <param name="setting">The name of the setting that holds the default.</param>
    /// <param name="tenantId">The caller's tenant, whose scope the default is read in; <see langword="null"/> reads the server's.</param>
    /// <param name="ownerKind">What is being made, as a person says it ("schedule", "notification rule").</param>
    /// <param name="ownerName">The name of what is being made.</param>
    /// <param name="field">The value's name, as a person says it.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">Cancels the read of the setting.</param>
    /// <returns>The value; a failure naming the owner, the field and the setting when neither is there.</returns>
    public static Task<IGenericResult<T>> Resolve<T>(
        T? stated, Lazy<IEffectiveSettingsProvider>? settings, string setting, Guid? tenantId, string ownerKind, string ownerName, string field, ILogger logger,
        CancellationToken cancellationToken = default)
        where T : struct
        => ResolveForType(stated, settings, setting, typeName: null, tenantId, ownerKind, ownerName, field, logger, cancellationToken);

    /// <summary>
    /// The 1.8.0 synchronous form of <c>ResolveForType</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public static IGenericResult<T> ResolveForType<T>(T? stated, Lazy<IEffectiveSettingsProvider>? settings, string setting, string? typeName, Guid? tenantId, string ownerKind, string ownerName, string field, ILogger logger) where T : struct
        => ResolveForType<T>(stated, settings, setting, typeName, tenantId, ownerKind, ownerName, field, logger, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>
    /// Resolves a value type whose default is layered by type (FDW-3823): the stated value, else the type's setting
    /// (<see cref="ForType"/>), else the server-wide setting.
    /// </summary>
    /// <typeparam name="T">The value's type, as the setting's value reads.</typeparam>
    /// <param name="stated">The value the caller states, or <see langword="null"/> when it states none.</param>
    /// <param name="settings">The host's settings; <see langword="null"/> in a host that registers no settings.</param>
    /// <param name="setting">The name of the server-wide setting that holds the default.</param>
    /// <param name="typeName">The connection, service or other type whose own setting overrides the server-wide one; <see langword="null"/> when none does.</param>
    /// <param name="tenantId">The caller's tenant, whose scope the default is read in; <see langword="null"/> reads the server's.</param>
    /// <param name="ownerKind">What is being made, as a person says it.</param>
    /// <param name="ownerName">The name of what is being made.</param>
    /// <param name="field">The value's name, as a person says it.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">Cancels the read of the setting.</param>
    /// <returns>The value; a failure naming the owner, the field and the server-wide setting when none is there.</returns>
    /// <remarks>
    /// Mike, 2026-11-04: "clearly you should have a default server value ... connection type should override those for each connection type or
    /// maybe service type". A type that needs its own value gets a row named <c>{setting}.{typeName}</c>; every other type reads the server's.
    /// </remarks>
    public static async Task<IGenericResult<T>> ResolveForType<T>(
        T? stated, Lazy<IEffectiveSettingsProvider>? settings, string setting, string? typeName, Guid? tenantId, string ownerKind, string ownerName, string field,
        ILogger logger, CancellationToken cancellationToken = default)
        where T : struct
    {
        if (stated is { } own)
        {
            return GenericResult<T>.Success(own);
        }

        var provider = Provider(settings, setting, ownerKind, ownerName, field, logger);
        if (provider.IsFailure)
        {
            return provider.ToNewResult<T>();
        }

        if (provider.Value is { } read)
        {
            if (!string.IsNullOrWhiteSpace(typeName))
            {
                var typed = await read.Read<T>(ForType(setting, typeName), tenantId, null, cancellationToken).ConfigureAwait(false);
                if (typed.IsFailure || typed.Value is not { } ofType)
                {
                    return typed.ToNewResult<T>();
                }

                if (ofType.TryGetValue(out var typedValue))
                {
                    return GenericResult<T>.Success(typedValue);
                }
            }

            var ofServer = await read.Read<T>(setting, tenantId, null, cancellationToken).ConfigureAwait(false);
            if (ofServer.IsFailure || ofServer.Value is not { } server)
            {
                return ofServer.ToNewResult<T>();
            }

            if (server.TryGetValue(out var serverValue))
            {
                return GenericResult<T>.Success(serverValue);
            }
        }

        return GenericResult<T>.Failure(InstanceDefaultLog.NotStated(logger, ownerKind, ownerName, field, setting));
    }

    /// <summary>
    /// The 1.8.0 synchronous form of <c>ResolveText</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public static IGenericResult<string> ResolveText(string? stated, Lazy<IEffectiveSettingsProvider>? settings, string setting, Guid? tenantId, string ownerKind, string ownerName, string field, ILogger logger)
        => ResolveText(stated, settings, setting, tenantId, ownerKind, ownerName, field, logger, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>Resolves text: an empty or blank value counts as not stated.</summary>
    /// <param name="stated">The text the caller states, or <see langword="null"/> or blank when it states none.</param>
    /// <param name="settings">The host's settings; <see langword="null"/> in a host that registers no settings.</param>
    /// <param name="setting">The name of the setting that holds the default.</param>
    /// <param name="tenantId">The caller's tenant, whose scope the default is read in; <see langword="null"/> reads the server's.</param>
    /// <param name="ownerKind">What is being made, as a person says it.</param>
    /// <param name="ownerName">The name of what is being made.</param>
    /// <param name="field">The value's name, as a person says it.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">Cancels the read of the setting.</param>
    /// <returns>The text, not blank; a failure naming the owner, the field and the setting when neither is there.</returns>
    public static Task<IGenericResult<string>> ResolveText(
        string? stated, Lazy<IEffectiveSettingsProvider>? settings, string setting, Guid? tenantId, string ownerKind, string ownerName, string field, ILogger logger,
        CancellationToken cancellationToken = default)
        => ResolveTextForType(stated, settings, setting, typeName: null, tenantId, ownerKind, ownerName, field, logger, cancellationToken);

    /// <summary>
    /// The 1.8.0 synchronous form of <c>ResolveTextForType</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public static IGenericResult<string> ResolveTextForType(string? stated, Lazy<IEffectiveSettingsProvider>? settings, string setting, string? typeName, Guid? tenantId, string ownerKind, string ownerName, string field, ILogger logger)
        => ResolveTextForType(stated, settings, setting, typeName, tenantId, ownerKind, ownerName, field, logger, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>Resolves text whose default is layered by type (FDW-3823): an empty or blank value counts as not stated.</summary>
    /// <param name="stated">The text the caller states, or <see langword="null"/> or blank when it states none.</param>
    /// <param name="settings">The host's settings; <see langword="null"/> in a host that registers no settings.</param>
    /// <param name="setting">The name of the server-wide setting that holds the default.</param>
    /// <param name="typeName">The type whose own setting overrides the server-wide one; <see langword="null"/> when none does.</param>
    /// <param name="tenantId">The caller's tenant, whose scope the default is read in; <see langword="null"/> reads the server's.</param>
    /// <param name="ownerKind">What is being made, as a person says it.</param>
    /// <param name="ownerName">The name of what is being made.</param>
    /// <param name="field">The value's name, as a person says it.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">Cancels the read of the setting.</param>
    /// <returns>The text, not blank; a failure naming the owner, the field and the server-wide setting when none is there.</returns>
    public static async Task<IGenericResult<string>> ResolveTextForType(
        string? stated, Lazy<IEffectiveSettingsProvider>? settings, string setting, string? typeName, Guid? tenantId, string ownerKind, string ownerName,
        string field, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(stated))
        {
            return GenericResult<string>.Success(stated);
        }

        var provider = Provider(settings, setting, ownerKind, ownerName, field, logger);
        if (provider.IsFailure)
        {
            return provider.ToNewResult<string>();
        }

        if (provider.Value is { } read)
        {
            if (!string.IsNullOrWhiteSpace(typeName))
            {
                var typed = await read.Read<string>(ForType(setting, typeName), tenantId, null, cancellationToken).ConfigureAwait(false);
                if (typed.IsFailure || typed.Value is not { } ofType)
                {
                    return typed.ToNewResult<string>();
                }

                if (ofType.TryGetValue(out var typedValue) && !string.IsNullOrWhiteSpace(typedValue))
                {
                    return GenericResult<string>.Success(typedValue);
                }
            }

            var ofServer = await read.Read<string>(setting, tenantId, null, cancellationToken).ConfigureAwait(false);
            if (ofServer.IsFailure || ofServer.Value is not { } server)
            {
                return ofServer.ToNewResult<string>();
            }

            if (server.TryGetValue(out var serverValue) && !string.IsNullOrWhiteSpace(serverValue))
            {
                return GenericResult<string>.Success(serverValue);
            }
        }

        return GenericResult<string>.Failure(InstanceDefaultLog.NotStated(logger, ownerKind, ownerName, field, setting));
    }

    /// <summary>The name of a type's own default setting, which overrides the server-wide <paramref name="setting"/>: <c>{setting}.{typeName}</c>.</summary>
    /// <param name="setting">The server-wide setting's name.</param>
    /// <param name="typeName">The type's name.</param>
    /// <returns>The type's setting name.</returns>
    public static string ForType(string setting, string typeName) => setting + "." + typeName;

    private static IGenericResult<IEffectiveSettingsProvider> Provider(
        Lazy<IEffectiveSettingsProvider>? settings, string setting, string ownerKind, string ownerName, string field, ILogger logger)
    {
        if (settings is null)
        {
            return GenericResult<IEffectiveSettingsProvider>.Failure(InstanceDefaultLog.NoSettings(logger, ownerKind, ownerName, field, setting));
        }

        try
        {
            return GenericResult<IEffectiveSettingsProvider>.Success(settings.Value);
        }
        catch (InvalidOperationException ex)
        {
            // Why: the settings are read through connections, so a connection that states no value while the connection the settings are read
            // through is being made asks for the provider it is itself a part of. That is a defect of its configuration, and it says so.
            return GenericResult<IEffectiveSettingsProvider>.Failure(InstanceDefaultLog.ReadThroughItselfThrew(logger, ex, ownerKind, ownerName, field, setting));
        }
    }
}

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
/// A default is in configuration, never hardcoded, and is read through the configuration provider so that the scope chain applies.
/// A create path calls this for each value its request may leave
/// out, so the stored row always states the value it was given.
/// </remarks>
public static class InstanceDefault
{
    /// <summary>Resolves a value type.</summary>
    /// <typeparam name="T">The value's type, as the setting's value reads.</typeparam>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<T>> Resolve<T, TOwner>(
        T? stated, Lazy<IEffectiveSettingsProvider>? settings, string setting, Guid? tenantId, string ownerKind, string ownerName, string field, ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
        where T : struct
        => ResolveForType(stated, settings, setting, typeName: null, tenantId, ownerKind, ownerName, field, logger, cancellationToken);

    /// <summary>
    /// Resolves a value type whose default is layered by type (FDW-3823): the stated value, else the type's setting
    /// (<see cref="ForType"/>), else the server-wide setting.
    /// </summary>
    /// <typeparam name="T">The value's type, as the setting's value reads.</typeparam>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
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
    /// There is a server-wide default value, and a type can override it. A type that needs its own value gets a row named <c>{setting}.{typeName}</c>; every other type reads the server's.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<T>> ResolveForType<T, TOwner>(
        T? stated, Lazy<IEffectiveSettingsProvider>? settings, string setting, string? typeName, Guid? tenantId, string ownerKind, string ownerName, string field,
        ILogger<TOwner> logger, CancellationToken cancellationToken = default)
        where T : struct
    {
        if (stated is { } own)
        {
            return Result<T>.Succeeded(own);
        }

        var provider = Provider(settings, setting, ownerKind, ownerName, field, logger);
        if (!provider.HasSucceeded(out var providerValue))
        {
            return provider.PassUp<T>();
        }

        if (providerValue is { } read)
        {
            if (!string.IsNullOrWhiteSpace(typeName))
            {
                var typed = await read.Read<T>(ForType(setting, typeName), tenantId, null, cancellationToken).ConfigureAwait(false);
                if (!typed.HasSucceeded(out var typedRead) || typedRead is not { } ofType)
                {
                    return typed.PassUp<T>();
                }

                if (ofType.TryGetValue(out var typedValue))
                {
                    return Result<T>.Succeeded(typedValue);
                }
            }

            var ofServer = await read.Read<T>(setting, tenantId, null, cancellationToken).ConfigureAwait(false);
            if (!ofServer.HasSucceeded(out var ofServerValue) || ofServerValue is not { } server)
            {
                return ofServer.PassUp<T>();
            }

            if (server.TryGetValue(out var serverValue))
            {
                return Result<T>.Succeeded(serverValue);
            }
        }

        return Failure.From(InstanceDefaultLog<TOwner>.NotStated(logger, ownerKind, ownerName, field, setting));
    }

    /// <summary>Resolves text: an empty or blank value counts as not stated.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<string>> ResolveText<TOwner>(
        string? stated, Lazy<IEffectiveSettingsProvider>? settings, string setting, Guid? tenantId, string ownerKind, string ownerName, string field, ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
        => ResolveTextForType(stated, settings, setting, typeName: null, tenantId, ownerKind, ownerName, field, logger, cancellationToken);

    /// <summary>Resolves text whose default is layered by type (FDW-3823): an empty or blank value counts as not stated.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<string>> ResolveTextForType<TOwner>(
        string? stated, Lazy<IEffectiveSettingsProvider>? settings, string setting, string? typeName, Guid? tenantId, string ownerKind, string ownerName,
        string field, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(stated))
        {
            return Result<string>.Succeeded(stated);
        }

        var provider = Provider(settings, setting, ownerKind, ownerName, field, logger);
        if (!provider.HasSucceeded(out var providerValue))
        {
            return provider.PassUp<string>();
        }

        if (providerValue is { } read)
        {
            if (!string.IsNullOrWhiteSpace(typeName))
            {
                var typed = await read.Read<string>(ForType(setting, typeName), tenantId, null, cancellationToken).ConfigureAwait(false);
                if (!typed.HasSucceeded(out var typedRead) || typedRead is not { } ofType)
                {
                    return typed.PassUp<string>();
                }

                if (ofType.TryGetValue(out var typedValue) && !string.IsNullOrWhiteSpace(typedValue))
                {
                    return Result<string>.Succeeded(typedValue);
                }
            }

            var ofServer = await read.Read<string>(setting, tenantId, null, cancellationToken).ConfigureAwait(false);
            if (!ofServer.HasSucceeded(out var ofServerValue) || ofServerValue is not { } server)
            {
                return ofServer.PassUp<string>();
            }

            if (server.TryGetValue(out var serverValue) && !string.IsNullOrWhiteSpace(serverValue))
            {
                return Result<string>.Succeeded(serverValue);
            }
        }

        return Failure.From(InstanceDefaultLog<TOwner>.NotStated(logger, ownerKind, ownerName, field, setting));
    }

    /// <summary>The name of a type's own default setting, which overrides the server-wide <paramref name="setting"/>: <c>{setting}.{typeName}</c>.</summary>
    /// <param name="setting">The server-wide setting's name.</param>
    /// <param name="typeName">The type's name.</param>
    /// <returns>The type's setting name.</returns>
    public static string ForType(string setting, string typeName) => setting + "." + typeName;

    [ReturnsResultCodes(62051, 62058)]
    private static Result<IEffectiveSettingsProvider> Provider<TOwner>(
        Lazy<IEffectiveSettingsProvider>? settings, string setting, string ownerKind, string ownerName, string field, ILogger<TOwner> logger)
    {
        if (settings is null)
        {
            return Failure.From(InstanceDefaultLog<TOwner>.NoSettings(logger, ownerKind, ownerName, field, setting));
        }

        try
        {
            return Result<IEffectiveSettingsProvider>.Succeeded(settings.Value);
        }
        catch (InvalidOperationException ex)
        {
            // Why: the settings are read through connections, so a connection that states no value while the connection the settings are read
            // through is being made asks for the provider it is itself a part of. That is a defect of its configuration, and it says so.
            return Failure.From(InstanceDefaultLog<TOwner>.ReadThroughItselfThrew(logger, ex, ownerKind, ownerName, field, setting));
        }
    }
}

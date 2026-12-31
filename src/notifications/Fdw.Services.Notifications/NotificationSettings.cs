using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Results;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Logging;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Notifications;

/// <summary>
/// Sets the settings a notification type declares onto a configuration, refusing any the type does not declare (FDW-2931).
/// </summary>
/// <remarks>
/// The settings are set by the name of the property that holds them, through the configuration's mapper, so nothing here
/// names a notification type. A secret setting is never given as a value: it is satisfied by the notification naming a
/// secret manager and a key.
/// </remarks>
public static class NotificationSettings
{
    /// <summary>Sets the given values onto a configuration after checking each against the type's declared settings.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="type">The notification type, which declares the settings.</param>
    /// <param name="configuration">The configuration to set them on.</param>
    /// <param name="values">The values by setting name; none leaves the settings as they are.</param>
    /// <param name="creating">True when the notification is being made, so a required setting that is not given is refused.</param>
    /// <param name="logger">The logger the refusals are written to.</param>
    /// <returns>Success, or the refusal naming the first setting that cannot be taken.</returns>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public static Result Apply<TOwner>(
        INotificationType type,
        INotificationImplementationConfiguration configuration,
        IReadOnlyDictionary<string, JsonElement>? values,
        bool creating,
        ILogger<TOwner> logger)
    {
        if (values is not null)
        {
            foreach (var given in values)
            {
                var set = SetOne(type, configuration, given.Key, given.Value, logger);
                if (!set.IsSuccess)
                {
                    return set;
                }
            }
        }

        return creating ? Required(type, configuration, values, logger, defaulted: false) : Result.Succeeded();
    }

    /// <summary>
    /// Sets the given values onto a configuration being made, gives each declared setting that is not given and names a
    /// <see cref="NotificationSettingField.DefaultSetting"/> that setting's value for the caller's tenant, and then refuses a required one still missing (FDW-3580).
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="type">The notification type, which declares the settings.</param>
    /// <param name="configuration">The configuration being made.</param>
    /// <param name="values">The values by setting name.</param>
    /// <param name="settings">The host's settings, which hold the defaults; <see langword="null"/> in a host that registers no settings.</param>
    /// <param name="tenantId">The caller's tenant, whose scope the defaults are read in.</param>
    /// <param name="name">The name of the notification being made.</param>
    /// <param name="logger">The logger the refusals are written to.</param>
    /// <param name="cancellationToken">Cancels the read of the defaults.</param>
    /// <returns>Success, or the refusal naming the first setting that cannot be taken or has no value.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> ApplyNew<TOwner>(
        INotificationType type,
        INotificationImplementationConfiguration configuration,
        IReadOnlyDictionary<string, JsonElement>? values,
        Lazy<IEffectiveSettingsProvider>? settings,
        Guid? tenantId,
        string name,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        var given = Apply(type, configuration, values, creating: false, logger);
        if (!given.IsSuccess)
        {
            return given;
        }

        foreach (var field in type.Settings.Where(declared => declared.DefaultSetting is not null && !declared.IsSecret && !IsGiven(values, declared)))
        {
            var read = await Default(field, settings, tenantId, type.Name, name, logger, cancellationToken).ConfigureAwait(false);
            if (!read.HasSucceeded(out var readValue) || readValue is not { } value)
            {
                return read.PassUp();
            }

            // A setting the configuration cannot take (an init-only property, or a configuration with no mapper) is refused, never answered as set (FDW-8590).
            var mapper = MapperOf(configuration.GetType(), type.Name, logger);
            if (!mapper.HasSucceeded(out var mapperValue) || mapperValue is not { } found)
            {
                return mapper.PassUp();
            }

            var set = found.SetValue(configuration, field.Name, value);
            if (!set.IsSuccess)
            {
                return set;
            }
        }

        return Required(type, configuration, values, logger, defaulted: true);
    }

    /// <summary>
    /// Refuses a notification type that declares a setting its configuration cannot take: a property that is init-only can be set only by building the whole
    /// configuration, so setting it answers a failure, and a type that declares one can never take it (FDW-8590).
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="type">The notification type, which declares the settings.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>Success, or the refusal naming the type and the settings, or the type and its configuration when the configuration has no mapper.</returns>
    [ReturnsResultCodes(90002, 91010)]
    [ReturnsResultCodeRange(61030, 61031)]
    public static Result Check<TOwner>(INotificationType type, ILogger<TOwner> logger)
    {
        // A type that declares no setting a value is given for has nothing to set, so it needs no mapper.
        if (!type.Settings.Any(declared => !declared.IsSecret))
        {
            return Result.Succeeded();
        }

        var configuration = type.NewConfiguration().GetType();
        var mapper = MapperOf(configuration, type.Name, logger);
        if (!mapper.HasSucceeded(out var mapperValue) || mapperValue is not { } found)
        {
            return mapper.PassUp();
        }

        var initOnly = type.Settings
            .Where(declared => !declared.IsSecret && found.InitOnlyPropertyNames.Contains(declared.Name, StringComparer.Ordinal))
            .Select(declared => declared.Name)
            .ToList();
        return initOnly.Count == 0
            ? Result.Succeeded()
            : Failure.From(NotificationSettingLog<TOwner>.SettingsInitOnly(logger, type.Name, string.Join(", ", initOnly), configuration.Name));
    }

    // The default of one declared setting, read as the setting's own data type.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<object>> Default<TOwner>(
        NotificationSettingField field, Lazy<IEffectiveSettingsProvider>? settings, Guid? tenantId, string typeName, string name, ILogger<TOwner> logger,
        CancellationToken cancellationToken)
    {
        var setting = field.DefaultSetting ?? throw new ArgumentException("The field names no default setting.", nameof(field));
        var owner = typeName + " notification";
        return field.DataType switch
        {
            NotificationSettingTypes.Number => Boxed(await InstanceDefault.Resolve<int, TOwner>(null, settings, setting, tenantId, owner, name, field.Name, logger, cancellationToken).ConfigureAwait(false)),
            NotificationSettingTypes.Flag => Boxed(await InstanceDefault.Resolve<bool, TOwner>(null, settings, setting, tenantId, owner, name, field.Name, logger, cancellationToken).ConfigureAwait(false)),
            _ => Boxed(await InstanceDefault.ResolveText(null, settings, setting, tenantId, owner, name, field.Name, logger, cancellationToken).ConfigureAwait(false)),
        };
    }

    [ReturnsResultCodes(91010)]
    [ReturnsCodesOfArgument(nameof(read))]
    private static Result<object> Boxed<T>(Result<T> read) =>
        read.HasSucceeded(out var readValue) && readValue is { } value ? Result<object>.Succeeded(value) : read.PassUp<object>();

    private static bool IsGiven(IReadOnlyDictionary<string, JsonElement>? values, NotificationSettingField field) =>
        values is not null && values.Keys.Any(key => string.Equals(key, field.Name, StringComparison.OrdinalIgnoreCase));

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private static Result SetOne<TOwner>(
        INotificationType type, INotificationImplementationConfiguration configuration, string name, JsonElement value, ILogger<TOwner> logger)
    {
        var field = type.Settings.FirstOrDefault(declared => string.Equals(declared.Name, name, StringComparison.OrdinalIgnoreCase));
        if (field is null)
        {
            return Failure.From(NotificationSettingLog<TOwner>.SettingUnknown(logger, name, type.Name));
        }

        if (field.IsSecret)
        {
            return Failure.From(NotificationSettingLog<TOwner>.SettingIsSecret(logger, field.Name));
        }

        if (!TryRead(field, value, out var read))
        {
            return Failure.From(NotificationSettingLog<TOwner>.SettingNotReadable(logger, field.Name, field.DataType));
        }

        // The answer of the mapper is the answer: an init-only property is not set, so the setting is not taken (FDW-8590).
        var mapper = MapperOf(configuration.GetType(), type.Name, logger);
        return !mapper.HasSucceeded(out var mapperValue) || mapperValue is not { } found ? mapper.PassUp() : found.SetValue(configuration, field.Name, read);
    }

    // The mapper of a configuration type. A type with none can take no setting, so it is refused; the collection's NotFound is never asked to set a value (FDW-8590).
    [ReturnsResultCodes(61031)]
    private static Result<IPocoMapper> MapperOf<TOwner>(Type configuration, string typeName, ILogger<TOwner> logger)
    {
        var mapper = PocoMapperCollection.ByName(configuration.Name);
        return mapper == PocoMapperCollection.NotFound
            ? Failure.From(NotificationSettingLog<TOwner>.ConfigurationNotMapped(logger, typeName, configuration.Name))
            : Result<IPocoMapper>.Succeeded(mapper);
    }

    [ReturnsResultCodeRange(21033, 21034)]
    private static Result Required<TOwner>(
        INotificationType type, INotificationImplementationConfiguration configuration, IReadOnlyDictionary<string, JsonElement>? values, ILogger<TOwner> logger,
        bool defaulted)
    {
        foreach (var field in type.Settings.Where(declared => declared.IsRequired))
        {
            if (field.IsSecret)
            {
                if (string.IsNullOrWhiteSpace(configuration.SecretManagerName) || string.IsNullOrWhiteSpace(configuration.SecretKeyName))
                {
                    return Failure.From(NotificationSettingLog<TOwner>.SettingSecretNotNamed(logger, field.Name, type.Name));
                }

                continue;
            }

            // A setting that took its default (ApplyNew) has a value although it was not given.
            if (!IsGiven(values, field) && !(defaulted && field.DefaultSetting is not null))
            {
                return Failure.From(NotificationSettingLog<TOwner>.SettingMissing(logger, field.Name, type.Name));
            }
        }

        return Result.Succeeded();
    }

    private static bool TryRead(NotificationSettingField field, JsonElement value, out object? read)
    {
        read = null;
        switch (field.DataType)
        {
            case NotificationSettingTypes.Text when value.ValueKind == JsonValueKind.String:
                read = value.GetString();
                return true;
            case NotificationSettingTypes.Number when value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number):
                read = number;
                return true;
            case NotificationSettingTypes.Flag when value.ValueKind is JsonValueKind.True or JsonValueKind.False:
                read = value.GetBoolean();
                return true;
            default:
                return false;
        }
    }
}

using System;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Conventions;
using Fdw.Results;
using Fdw.Services.Settings.Logging;
using Fdw.ServiceTypes;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Settings;

/// <summary>
/// Fills each value a create request's configuration body leaves out (FDW-3580, FDW-3823): the service type's tuning default (the host's
/// registration override, else the value the type or its domain declares, <see cref="ServiceTypeDefaults"/>), else, for a property that still
/// names one with <see cref="DefaultSettingAttribute"/>, the instance setting read for the caller's tenant. A value the caller chooses has
/// neither: its validator refuses the request. A property marked <see cref="ResolvedAtUseAttribute"/> is left out, and resolved when the
/// service is built (FDW-4904).
/// </summary>
/// <remarks>
/// Why on the body and before binding: an omitted member is only visible there. Once the body is bound, an unstated
/// number or flag is a 0 or a false, indistinguishable from one the caller sent. Why a setting: a default is
/// configuration, never code. A value that is neither stated nor set refuses
/// the create, naming the field and the setting.
/// </remarks>
public static class ConfigurationCreateDefaults
{
    /// <summary>Fills the omitted defaultable members of <paramref name="body"/> in place.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="body">The create request's configuration body.</param>
    /// <param name="configurationType">The configuration type the body binds to; its properties carry the attributes.</param>
    /// <param name="option">The service type being created: its host override or declared tuning default
    /// (<see cref="ServiceTypeDefaults"/>) fills an omitted member first; <see langword="null"/> when no type declares any.</param>
    /// <param name="isStated">Whether the body states a property, by the property's name (a caller with aliases says so here).</param>
    /// <param name="settings">The settings that hold the defaults.</param>
    /// <param name="tenantId">The caller's tenant, whose settings apply.</param>
    /// <param name="ownerKind">What is being created, as a person says it ("connection", "secret manager").</param>
    /// <param name="ownerName">The name of what is being created, for the messages.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">Cancels the read of the settings.</param>
    /// <returns>The body with every defaultable member stated, or the first refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<JsonObject>> Fill<TOwner>(
        JsonObject body,
        Type configurationType,
        IServiceType? option,
        Func<string, bool> isStated,
        Lazy<IEffectiveSettingsProvider> settings,
        Guid? tenantId,
        string ownerKind,
        string ownerName,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        foreach (var property in configurationType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (isStated(property.Name))
                continue;

            // A choice only the caller makes has no default: refuse the body that leaves it out (FDW-3823).
            if (property.GetCustomAttribute<CallerChoiceAttribute>() is not null)
                return Failure.From(InstanceDefaultLog<TOwner>.ChoiceNotStated(logger, ownerKind, ownerName, property.Name));

            // A default resolved where the service is built is not written into the row (FDW-4904): the factory takes the type's default as the
            // host resolved it at registration, so a later registration override reaches this row too.
            if (property.GetCustomAttribute<ResolvedAtUseAttribute>() is not null)
            {
                InstanceDefaultLog<TOwner>.LeftForUse(logger, ownerKind, ownerName, property.Name);
                continue;
            }

            // The type carries its tuning defaults (FDW-3823), changeable at
            // registration: the host's override, else the option's declared value.
            if (option is not null && ServiceTypeDefaults.TryResolve(option, property.Name, out var carried) && carried is not null)
            {
                body[JsonNamingPolicy.CamelCase.ConvertName(property.Name)] = JsonSerializer.SerializeToNode(carried);
                InstanceDefaultLog<TOwner>.TakenFromType(logger, ownerKind, ownerName, property.Name, option.Name);
                continue;
            }

            if (property.GetCustomAttribute<DefaultSettingAttribute>() is not { } declared)
                continue;

            var value = await Read(property, declared.Setting, option?.Name, settings, tenantId, ownerKind, ownerName, logger, cancellationToken).ConfigureAwait(false);
            if (!value.HasSucceeded(out var valueValue))
                return value.PassUp<JsonObject>();

            body[JsonNamingPolicy.CamelCase.ConvertName(property.Name)] = valueValue;
            InstanceDefaultLog<TOwner>.Taken(logger, ownerKind, ownerName, property.Name, declared.Setting);
        }

        return Result<JsonObject>.Succeeded(body);
    }

    /// <summary>Whether <paramref name="body"/> states <paramref name="property"/>: it carries the member, by any casing, with a value.</summary>
    /// <param name="body">The create request's configuration body.</param>
    /// <param name="property">The configuration property's name.</param>
    /// <returns><see langword="true"/> when the body states the property.</returns>
    public static bool IsStated(JsonObject body, string property)
    {
        return body.Any(member => member.Value is not null && string.Equals(member.Key, property, StringComparison.OrdinalIgnoreCase));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<JsonNode?>> Read<TOwner>(
        PropertyInfo property, string setting, string? typeName, Lazy<IEffectiveSettingsProvider> settings, Guid? tenantId, string ownerKind, string ownerName, ILogger<TOwner> logger,
        CancellationToken cancellationToken)
    {
        var type = property.PropertyType.WithoutNullable();
        if (type == typeof(string))
        {
            var text = await InstanceDefault.ResolveTextForType(null, settings, setting, typeName, tenantId, ownerKind, ownerName, property.Name, logger, cancellationToken).ConfigureAwait(false);
            return !text.HasSucceeded(out var textValue) ? text.PassUp<JsonNode?>() : (JsonValue.Create(textValue)) is { } found ? Result<JsonNode?>.Succeeded(found) : Result<JsonNode?>.NoValue();
        }

        if (type == typeof(int))
        {
            var number = await InstanceDefault.ResolveForType<int, TOwner>(null, settings, setting, typeName, tenantId, ownerKind, ownerName, property.Name, logger, cancellationToken).ConfigureAwait(false);
            return !number.HasSucceeded(out var numberValue) ? number.PassUp<JsonNode?>() : Result<JsonNode?>.Succeeded(JsonValue.Create(numberValue));
        }

        if (type == typeof(bool))
        {
            var flag = await InstanceDefault.ResolveForType<bool, TOwner>(null, settings, setting, typeName, tenantId, ownerKind, ownerName, property.Name, logger, cancellationToken).ConfigureAwait(false);
            return !flag.HasSucceeded(out var flagValue) ? flag.PassUp<JsonNode?>() : Result<JsonNode?>.Succeeded(JsonValue.Create(flagValue));
        }

        return Failure.From(InstanceDefaultLog<TOwner>.TypeUnsupported(logger, ownerKind, ownerName, property.Name, setting, type.Name));
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Endpoints.ConfigurationMetadata;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.SecretManagers.Endpoints.Logging;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.SecretManagers.Endpoints;

/// <summary>
/// Reads the settings a caller sends for a secret manager type into that type's own configuration (FDW-2890): the one reader create and update share.
/// </summary>
/// <remarks>
/// A setting the type does not take is refused, naming it and listing those it takes: a member that is accepted and ignored tells a person a change was
/// saved when it was not. An update lays the sent settings over the stored ones, so a member left out keeps its value.
/// </remarks>
public static class SecretManagerSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Reads the sent settings as the named type's configuration.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="typeName">The secret manager type the settings are for.</param>
    /// <param name="sent">The settings the caller sent.</param>
    /// <param name="stored">The settings already stored, laid under the sent ones; none for a new secret manager.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The configuration, or a coded refusal that names the type, the setting or the reason.</returns>
    [ReturnsResultCodes(91010)]
    [ReturnsResultCodeRange(21000, 21003)]
    public static Result<ISecretManagerImplementationConfiguration> Read<TOwner>(
        string typeName, JsonElement? sent, ISecretManagerImplementationConfiguration? stored, ILogger<TOwner> logger)
    {
        var merged = Merged(typeName, sent, stored, logger);
        return !merged.HasSucceeded(out var mergedValue) || mergedValue is not { } found
            ? merged.PassUp<ISecretManagerImplementationConfiguration>()
            : Deserialize(found.Option.ConfigurationType, typeName, found.Body, logger);
    }

    /// <summary>
    /// Reads the sent settings of a new secret manager: a value the caller leaves out takes the
    /// tuning default its secret manager type carries (FDW-3823): the host's registration override, else the value the type declares.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="typeName">The secret manager type the settings are for.</param>
    /// <param name="sent">The settings the caller sent.</param>
    /// <param name="name">The secret manager being created, for the messages.</param>
    /// <param name="settings">The settings that hold the defaults.</param>
    /// <param name="tenantId">The caller's tenant, whose settings apply.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">Cancels the read of the settings.</param>
    /// <returns>The configuration, or a coded refusal that names the type, the setting or the reason.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<ISecretManagerImplementationConfiguration>> ReadNew<TOwner>(
        string typeName, JsonElement? sent, string name, Lazy<IEffectiveSettingsProvider> settings, Guid? tenantId, ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        var merged = Merged(typeName, sent, stored: null, logger);
        if (!merged.HasSucceeded(out var mergedValue) || mergedValue is not { } found)
        {
            return merged.PassUp<ISecretManagerImplementationConfiguration>();
        }

        // Why only here: only a create fills omitted values from settings; an update keeps the stored ones.
        var filled = await ConfigurationCreateDefaults.Fill(
            found.Body, found.Option.ConfigurationType, found.Option, property => ConfigurationCreateDefaults.IsStated(found.Body, property), settings, tenantId,
            "secret manager", name, logger, cancellationToken).ConfigureAwait(false);
        return !filled.HasSucceeded(out var filledValue) || filledValue is null
            ? filled.PassUp<ISecretManagerImplementationConfiguration>()
            : Deserialize(found.Option.ConfigurationType, typeName, filledValue, logger);
    }

    private sealed record MergedSettings(ISecretManagerType Option, JsonObject Body);

    // The type's own option and the stored settings with each sent member laid over them; the sync half both the update and the create read share.
    [ReturnsResultCodes(91010)]
    [ReturnsResultCodeRange(21000, 21003)]
    private static Result<MergedSettings> Merged<TOwner>(string typeName, JsonElement? sent, ISecretManagerImplementationConfiguration? stored, ILogger<TOwner> logger)
    {
        var option = SecretManagerTypes.ByName(typeName);
        if (ReferenceEquals(option, SecretManagerTypes.NotFound))
        {
            return Failure.From(SecretManagerEndpointLog<TOwner>.SecretManagerTypeUnknown(
                logger, typeName, string.Join(", ", SecretManagerTypes.All().Select(known => known.Value.Name))));
        }

        if (sent is not { ValueKind: JsonValueKind.Object } settings)
        {
            return Unreadable(typeName, "send the settings as a JSON object", logger).PassUp<MergedSettings>();
        }

        var merged = Merge(option.ConfigurationType, typeName, settings, stored, logger);
        return !merged.HasSucceeded(out var mergedValue) || mergedValue is null
            ? merged.PassUp<MergedSettings>()
            : Result<MergedSettings>.Succeeded(new MergedSettings(option, mergedValue));
    }

    // The stored settings, if any, with each sent member laid over them. A sent member the type does not take is refused.
    [ReturnsResultCodeRange(21001, 21003)]
    private static Result<JsonObject> Merge<TOwner>(
        Type configuration, string typeName, JsonElement settings, ISecretManagerImplementationConfiguration? stored, ILogger<TOwner> logger)
    {
        var body = stored is null ? new JsonObject() : JsonSerializer.SerializeToNode(stored, configuration, JsonOptions) as JsonObject;
        if (body is null)
        {
            return Failure.From(SecretManagerEndpointLog<TOwner>.SecretManagerSettingsUnreadable(
                logger, typeName, "the stored settings could not be read"));
        }

        var takes = Takes(configuration);
        foreach (var member in settings.EnumerateObject())
        {
            var taken = takes.FirstOrDefault(name => string.Equals(name, member.Name, StringComparison.OrdinalIgnoreCase));
            if (taken is null)
            {
                return Failure.From(SecretManagerEndpointLog<TOwner>.SecretManagerSettingUnknown(
                    logger, typeName, member.Name, string.Join(", ", takes)));
            }

            // Why: a client that read the settings back holds the mask in place of each secret, and sends it again to mean "keep what is stored"
            // (as for a connection), so it never replaces a stored secret.
            if (IsMask(member.Value))
            {
                continue;
            }

            if (CannotBeCleared(configuration, taken, member.Value))
            {
                return Failure.From(SecretManagerEndpointLog<TOwner>.SecretManagerSettingNotClearable(logger, typeName, taken));
            }

            body[taken] = JsonNode.Parse(member.Value.GetRawText());
        }

        return Result<JsonObject>.Succeeded(body);
    }

    private static bool IsMask(JsonElement value)
        => value.ValueKind == JsonValueKind.String && string.Equals(value.GetString(), ConnectionSecretMask.Value, StringComparison.Ordinal);

    // A null for a setting that always has a value cannot be stored as null: the stored value would come back unchanged while the caller was told
    // it was cleared. The setting's description (canBeEmpty) is built by the same rule.
    private static bool CannotBeCleared(Type configuration, string setting, JsonElement value)
        => value.ValueKind == JsonValueKind.Null
           && !ConfigurationPropertyExtractor.CanBeEmpty(configuration.GetProperty(setting, BindingFlags.Public | BindingFlags.Instance)!);

    [ReturnsResultCodes(21002)]
    private static Result<ISecretManagerImplementationConfiguration> Deserialize<TOwner>(Type configuration, string typeName, JsonObject body, ILogger<TOwner> logger)
    {
        try
        {
            return body.Deserialize(configuration, JsonOptions) is ISecretManagerImplementationConfiguration read
                ? Result<ISecretManagerImplementationConfiguration>.Succeeded(read)
                : Unreadable(typeName, "no settings were read", logger);
        }
        catch (JsonException unreadable)
        {
            return Unreadable(typeName, Reason(unreadable), logger);
        }
    }

    [ReturnsResultCodes(21002)]
    private static Result<ISecretManagerImplementationConfiguration> Unreadable<TOwner>(string typeName, string reason, ILogger<TOwner> logger)
        => Failure.From(SecretManagerEndpointLog<TOwner>.SecretManagerSettingsUnreadable(logger, typeName, reason));

    // The setting the reader stopped at, when it names one, then what it said.
    private static string Reason(JsonException unreadable)
        => string.IsNullOrEmpty(unreadable.Path) ? unreadable.Message : $"{unreadable.Path}: {unreadable.Message}";

    /// <summary>
    /// The settings a manager is set to, as a client reads them back: each setting the kind takes, with every secret one shown as the mask when
    /// it holds a value (and null when it does not), never as its value.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="option">The manager's kind.</param>
    /// <param name="stored">The manager's stored settings.</param>
    /// <param name="logger">Logger for the refusal.</param>
    /// <returns>The settings, or the failure when they cannot be read.</returns>
    [ReturnsResultCodes(21002)]
    public static Result<JsonObject> Shown<TOwner>(ISecretManagerType option, ISecretManagerImplementationConfiguration stored, ILogger<TOwner> logger)
    {
        if (JsonSerializer.SerializeToNode(stored, option.ConfigurationType, JsonOptions) is not JsonObject body)
        {
            return Failure.From(SecretManagerEndpointLog<TOwner>.SecretManagerSettingsUnreadable(
                logger, option.Name, "the stored settings could not be read"));
        }

        var secrets = ConfigurationPropertyExtractor.ExtractProperties(option.ConfigurationType)
            .Where(property => property.IsSecret)
            .Select(property => property.Name)
            .ToHashSet(StringComparer.Ordinal);

        var shown = new JsonObject();
        foreach (var name in Takes(option.ConfigurationType).Where(taken => body.ContainsKey(taken)))
        {
            shown[name] = secrets.Contains(name) && body[name] is not null
                ? JsonValue.Create(ConnectionSecretMask.Value)
                : body[name]?.DeepClone();
        }

        return Result<JsonObject>.Succeeded(shown);
    }

    /// <summary>
    /// The settings a kind takes: the members of its configuration class that can be set, other than the ones every implementation carries and the
    /// system fills. POST and PATCH accept exactly these, and the types route describes exactly these.
    /// </summary>
    /// <param name="configuration">The kind's configuration class.</param>
    /// <returns>The member names, ordered.</returns>
    public static IReadOnlyList<string> Takes(Type configuration)
    {
        var system = typeof(ISecretManagerImplementationConfiguration).GetProperties()
            .Concat(typeof(ISecretManagerImplementationConfiguration).GetInterfaces().SelectMany(contract => contract.GetProperties()))
            .Select(property => property.Name)
            .ToHashSet(StringComparer.Ordinal);

        return [.. configuration.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.CanWrite && !system.Contains(property.Name))
            .Select(property => property.Name)
            .OrderBy(name => name, StringComparer.Ordinal)];
    }
}

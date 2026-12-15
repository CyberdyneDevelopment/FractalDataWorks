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
    /// <param name="typeName">The secret manager type the settings are for.</param>
    /// <param name="sent">The settings the caller sent.</param>
    /// <param name="stored">The settings already stored, laid under the sent ones; none for a new secret manager.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The configuration, or a coded refusal that names the type, the setting or the reason.</returns>
    public static IGenericResult<ISecretManagerImplementationConfiguration> Read(
        string typeName, JsonElement? sent, ISecretManagerImplementationConfiguration? stored, ILogger logger)
    {
        var merged = Merged(typeName, sent, stored, logger);
        return merged.IsFailure || merged.Value is not { } found
            ? merged.ToNewResult<ISecretManagerImplementationConfiguration>()
            : Deserialize(found.Option.ConfigurationType, typeName, found.Body, logger);
    }

    /// <summary>
    /// The 1.8.0 synchronous form of <c>ReadNew</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public static IGenericResult<ISecretManagerImplementationConfiguration> ReadNew(string typeName, JsonElement? sent, string name, Lazy<IEffectiveSettingsProvider> settings, Guid? tenantId, ILogger logger)
        => ReadNew(typeName, sent, name, settings, tenantId, logger, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>
    /// Reads the sent settings of a new secret manager: a value the caller leaves out takes the
    /// tuning default its secret manager type carries (FDW-3823): the host's registration override, else the value the type declares.
    /// </summary>
    /// <param name="typeName">The secret manager type the settings are for.</param>
    /// <param name="sent">The settings the caller sent.</param>
    /// <param name="name">The secret manager being created, for the messages.</param>
    /// <param name="settings">The settings that hold the defaults.</param>
    /// <param name="tenantId">The caller's tenant, whose settings apply.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">Cancels the read of the settings.</param>
    /// <returns>The configuration, or a coded refusal that names the type, the setting or the reason.</returns>
    public static async Task<IGenericResult<ISecretManagerImplementationConfiguration>> ReadNew(
        string typeName, JsonElement? sent, string name, Lazy<IEffectiveSettingsProvider> settings, Guid? tenantId, ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var merged = Merged(typeName, sent, stored: null, logger);
        if (merged.IsFailure || merged.Value is not { } found)
        {
            return merged.ToNewResult<ISecretManagerImplementationConfiguration>();
        }

        // Why only here: only a create fills omitted values from settings; an update keeps the stored ones.
        var filled = await ConfigurationCreateDefaults.Fill(
            found.Body, found.Option.ConfigurationType, found.Option, property => ConfigurationCreateDefaults.IsStated(found.Body, property), settings, tenantId,
            "secret manager", name, logger, cancellationToken).ConfigureAwait(false);
        return filled.IsFailure || filled.Value is null
            ? filled.ToNewResult<ISecretManagerImplementationConfiguration>()
            : Deserialize(found.Option.ConfigurationType, typeName, filled.Value, logger);
    }

    private sealed record MergedSettings(ISecretManagerType Option, JsonObject Body);

    // The type's own option and the stored settings with each sent member laid over them; the sync half both the update and the create read share.
    private static IGenericResult<MergedSettings> Merged(string typeName, JsonElement? sent, ISecretManagerImplementationConfiguration? stored, ILogger logger)
    {
        var option = SecretManagerTypes.ByName(typeName);
        if (ReferenceEquals(option, SecretManagerTypes.NotFound))
        {
            return GenericResult<MergedSettings>.Failure(SecretManagerEndpointLog.SecretManagerTypeUnknown(
                logger, typeName, string.Join(", ", SecretManagerTypes.All().Select(known => known.Value.Name))));
        }

        if (sent is not { ValueKind: JsonValueKind.Object } settings)
        {
            return Unreadable(typeName, "send the settings as a JSON object", logger).ToNewResult<MergedSettings>();
        }

        var merged = Merge(option.ConfigurationType, typeName, settings, stored, logger);
        return merged.IsFailure || merged.Value is null
            ? merged.ToNewResult<MergedSettings>()
            : GenericResult<MergedSettings>.Success(new MergedSettings(option, merged.Value));
    }

    // The stored settings, if any, with each sent member laid over them. A sent member the type does not take is refused.
    private static IGenericResult<JsonObject> Merge(
        Type configuration, string typeName, JsonElement settings, ISecretManagerImplementationConfiguration? stored, ILogger logger)
    {
        var body = stored is null ? new JsonObject() : JsonSerializer.SerializeToNode(stored, configuration, JsonOptions) as JsonObject;
        if (body is null)
        {
            return GenericResult<JsonObject>.Failure(SecretManagerEndpointLog.SecretManagerSettingsUnreadable(
                logger, typeName, "the stored settings could not be read"));
        }

        var takes = Takes(configuration);
        foreach (var member in settings.EnumerateObject())
        {
            var taken = takes.FirstOrDefault(name => string.Equals(name, member.Name, StringComparison.OrdinalIgnoreCase));
            if (taken is null)
            {
                return GenericResult<JsonObject>.Failure(SecretManagerEndpointLog.SecretManagerSettingUnknown(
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
                return GenericResult<JsonObject>.Failure(SecretManagerEndpointLog.SecretManagerSettingNotClearable(logger, typeName, taken));
            }

            body[taken] = JsonNode.Parse(member.Value.GetRawText());
        }

        return GenericResult<JsonObject>.Success(body);
    }

    private static bool IsMask(JsonElement value)
        => value.ValueKind == JsonValueKind.String && string.Equals(value.GetString(), ConnectionSecretMask.Value, StringComparison.Ordinal);

    // A null for a setting that always has a value cannot be stored as null: the stored value would come back unchanged while the caller was told
    // it was cleared. The setting's description (canBeEmpty) is built by the same rule.
    private static bool CannotBeCleared(Type configuration, string setting, JsonElement value)
        => value.ValueKind == JsonValueKind.Null
           && !ConfigurationPropertyExtractor.CanBeEmpty(configuration.GetProperty(setting, BindingFlags.Public | BindingFlags.Instance)!);

    private static IGenericResult<ISecretManagerImplementationConfiguration> Deserialize(Type configuration, string typeName, JsonObject body, ILogger logger)
    {
        try
        {
            return body.Deserialize(configuration, JsonOptions) is ISecretManagerImplementationConfiguration read
                ? GenericResult<ISecretManagerImplementationConfiguration>.Success(read)
                : Unreadable(typeName, "no settings were read", logger);
        }
        catch (JsonException unreadable)
        {
            return Unreadable(typeName, Reason(unreadable), logger);
        }
    }

    private static IGenericResult<ISecretManagerImplementationConfiguration> Unreadable(string typeName, string reason, ILogger logger)
        => GenericResult<ISecretManagerImplementationConfiguration>.Failure(SecretManagerEndpointLog.SecretManagerSettingsUnreadable(logger, typeName, reason));

    // The setting the reader stopped at, when it names one, then what it said.
    private static string Reason(JsonException unreadable)
        => string.IsNullOrEmpty(unreadable.Path) ? unreadable.Message : $"{unreadable.Path}: {unreadable.Message}";

    /// <summary>
    /// The settings a manager is set to, as a client reads them back: each setting the kind takes, with every secret one shown as the mask when
    /// it holds a value (and null when it does not), never as its value.
    /// </summary>
    /// <param name="option">The manager's kind.</param>
    /// <param name="stored">The manager's stored settings.</param>
    /// <param name="logger">Logger for the refusal.</param>
    /// <returns>The settings, or the failure when they cannot be read.</returns>
    public static IGenericResult<JsonObject> Shown(ISecretManagerType option, ISecretManagerImplementationConfiguration stored, ILogger logger)
    {
        if (JsonSerializer.SerializeToNode(stored, option.ConfigurationType, JsonOptions) is not JsonObject body)
        {
            return GenericResult<JsonObject>.Failure(SecretManagerEndpointLog.SecretManagerSettingsUnreadable(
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

        return GenericResult<JsonObject>.Success(shown);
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

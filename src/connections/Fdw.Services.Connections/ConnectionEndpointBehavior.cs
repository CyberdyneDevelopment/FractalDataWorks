using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fdw.MessageLogging;
using FluentValidation;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Abstractions.Authentication;
using Fdw.Services.Connections.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections;

/// <summary>
/// The default <see cref="IConnectionEndpointBehavior"/>: binds, merges and shows a connection type's
/// configuration straight from its configuration class, with no per-type mapping code.
/// </summary>
/// <remarks>
/// <para>
/// Same approach as the secret manager and calculation endpoints: resolve the option, then read the JSON
/// into the option's configuration type. A connection type adds only what is genuinely its own, through
/// <see cref="Alias"/>, <see cref="MaskEntries"/> and <see cref="Validate"/>, called from its constructor
/// (see <see cref="ConnectionTypeBase{TService,TFactory,TConfiguration}"/>).
/// </para>
/// <para>
/// Merge works on JSON: the stored configuration is written out, the change is laid over it (nested
/// objects and dictionaries merge member by member, anything else is replaced, a masked value keeps what is
/// stored), and the result is read back. So a type needs no merge code for a dictionary it wants merged
/// rather than replaced.
/// </para>
/// </remarks>
public sealed class ConnectionEndpointBehavior : IConnectionEndpointBehavior<IConnectionImplementationConfiguration>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new CaseInsensitiveStringDictionaryConverter() },
    };

    // Why: every connection has these. They are the endpoint's own top-level fields (name, health checks,
    // discovery), not a connection type's settings, so they are left out of what a type shows.
    private static readonly HashSet<string> SharedMembers = new(
        typeof(IConnectionImplementationConfiguration).GetInterfaces()
            .Append(typeof(IConnectionImplementationConfiguration))
            .SelectMany(contract => contract.GetProperties())
            .Select(property => JsonNamingPolicy.CamelCase.ConvertName(property.Name)),
        StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, string> _aliases = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Func<IConnectionImplementationConfiguration, IReadOnlyDictionary<string, string?>, IDictionary<string, string?>>> _entryMasks =
        new(StringComparer.OrdinalIgnoreCase);
    // Each rule reads the configuration being saved and, for a rule that refuses by who stated a value, whether the request states
    // a key of a dictionary property (property, key).
    private readonly List<Func<IConnectionImplementationConfiguration, Func<string, string, bool>, ILogger, Result>> _rules = [];

    /// <summary>Initializes a new instance of the <see cref="ConnectionEndpointBehavior"/> class.</summary>
    /// <param name="configurationType">The connection type's configuration class.</param>
    public ConnectionEndpointBehavior(Type configurationType)
    {
        ConfigurationType = configurationType;
    }

    /// <inheritdoc />
    public Type ConfigurationType { get; }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, string> Aliases => _aliases;

    /// <summary>Accepts a deprecated flat field name for one of this type's configuration properties.</summary>
    /// <param name="field">The old request field (for example <c>baseUrl</c>).</param>
    /// <param name="property">The configuration property it sets (for example <c>Root</c>).</param>
    public void Alias(string field, string property) => _aliases[field] = property;

    /// <summary>
    /// Says which entries of a string dictionary property are secret. Without this, every entry of every
    /// string dictionary is masked, because an entry nobody declared is not safe to show.
    /// </summary>
    /// <param name="dictionaryProperty">The configuration property holding the dictionary.</param>
    /// <param name="mask">Returns the entries with the secret ones replaced by <see cref="ConnectionSecretMask.Value"/>.</param>
    public void MaskEntries(
        string dictionaryProperty,
        Func<IConnectionImplementationConfiguration, IReadOnlyDictionary<string, string?>, IDictionary<string, string?>> mask)
        => _entryMasks[dictionaryProperty] = mask;

    /// <summary>Adds a rule a bound or merged configuration must pass before it is saved.</summary>
    /// <param name="rule">Returns a failure, with its own logged message, to refuse the configuration.</param>
    public void Validate(Func<IConnectionImplementationConfiguration, ILogger, Result> rule)
        => _rules.Add((configuration, _, logger) => rule(configuration, logger));

    /// <summary>
    /// Adds a configuration validator as a rule a bound or merged configuration must pass before it is saved: every rule it fails is named
    /// in one refusal, so the person sees the member that is wrong where they made the mistake (FDW-3338).
    /// </summary>
    /// <param name="validator">The validator of the connection type's configuration class.</param>
    /// <param name="connectionTypeName">The connection type's name, for the refusal.</param>
    public void ValidateWith(IValidator validator, string connectionTypeName)
        => Validate((configuration, logger) =>
        {
            var validated = validator.Validate(new ValidationContext<object>(configuration));
            return validated.IsValid
                ? Result.Succeeded()
                : Failure.From(ConnectionEndpointBehaviorLog<ConnectionEndpointBehavior>.ConfigurationRejected(
                    logger.ForOwner<ConnectionEndpointBehavior>(), connectionTypeName, string.Join("; ", validated.Errors.Select(error => error.ErrorMessage))));
        });

    /// <summary>
    /// Declares which authentication method a connection's authentication dictionary belongs to, once, for both uses
    /// (FDW-4607): the method masks the dictionary's secret entries and every entry it does not expect when it is shown, and a
    /// configuration holding a key the method does not expect is refused before it is saved, with a message that names the
    /// keys and never their values. The refusal says whose keys they are: those the request states, or, when it states none of
    /// them, those the stored connection holds, which sending each blank clears (FDW-8468). A method no option answers to is
    /// left to the kind's own rule to refuse.
    /// </summary>
    /// <param name="dictionaryProperty">The configuration property holding the authentication dictionary.</param>
    /// <param name="connectionTypeName">The connection type's name, for the refusal.</param>
    /// <param name="authentication">Answers the authentication method the configuration names.</param>
    public void Authentication(
        string dictionaryProperty,
        string connectionTypeName,
        Func<IConnectionImplementationConfiguration, IConnectionAuthenticationType> authentication)
        => Authentication(dictionaryProperty, connectionTypeName, authentication, sharedProperties: null);

    /// <summary>
    /// Declares which authentication method a connection's authentication dictionary belongs to, and the plain settings a second owner the
    /// configuration names keeps in it (FDW-4938: an HTTP connection's paging style). A key the second owner expects is accepted and shown as
    /// it is; a key neither expects is refused and masked as <see cref="Authentication(string, string, Func{IConnectionImplementationConfiguration, IConnectionAuthenticationType})"/>
    /// does; a key the method expects stays the method's to mask.
    /// </summary>
    /// <param name="dictionaryProperty">The configuration property holding the authentication dictionary.</param>
    /// <param name="connectionTypeName">The connection type's name, for the refusal.</param>
    /// <param name="authentication">Answers the authentication method the configuration names.</param>
    /// <param name="sharedProperties">Answers the names the second owner expects; <see langword="null"/> when there is none.</param>
    public void Authentication(
        string dictionaryProperty,
        string connectionTypeName,
        Func<IConnectionImplementationConfiguration, IConnectionAuthenticationType> authentication,
        Func<IConnectionImplementationConfiguration, IReadOnlyList<string>>? sharedProperties)
    {
        MaskEntries(dictionaryProperty, (configuration, entries) =>
        {
            var method = authentication(configuration);
            var masked = method.MaskSecrets(entries, ConnectionSecretMask.Value);
            foreach (var shared in Shared(configuration))
            {
                if (entries.TryGetValue(shared, out var value) && !method.ExpectedProperties.Contains(shared, StringComparer.OrdinalIgnoreCase))
                    masked[shared] = value;
            }

            return masked;
        });
        _rules.Add((configuration, requestStates, logger) =>
        {
            if (ConfigurationType.GetProperty(dictionaryProperty)?.GetValue(configuration) is not IEnumerable<KeyValuePair<string, string?>> entries)
                return Failure.From(ConnectionEndpointBehaviorLog<ConnectionEndpointBehavior>.ConfigurationInvalid(
                    logger.ForOwner<ConnectionEndpointBehavior>(), connectionTypeName, $"'{dictionaryProperty}' is not a string dictionary of the configuration"));

            var method = authentication(configuration);
            if (string.IsNullOrEmpty(method.Name))
                return Result.Succeeded();

            // Why a blank entry is not counted (FDW-5014): an entry with no value states nothing. A merge keeps every key it has seen, so a
            // change of method or paging style clears the old one's settings by sending them blank, and those keys must not refuse the save.
            var shared = Shared(configuration);
            var unexpected = method.UnexpectedProperties(entries.Where(entry => !string.IsNullOrEmpty(entry.Value)).Select(entry => entry.Key))
                .Where(key => !shared.Contains(key, StringComparer.OrdinalIgnoreCase))
                .ToList();
            if (unexpected.Count == 0)
                return Result.Succeeded();

            // The request's own keys are refused first: a key the caller only inherited from the stored row is not theirs to withdraw.
            var requested = unexpected.Where(key => requestStates(dictionaryProperty, key)).ToList();
            return requested.Count > 0
                ? Failure.From(ConnectionEndpointBehaviorLog<ConnectionEndpointBehavior>.AuthenticationPropertyNotExpected(
                    logger.ForOwner<ConnectionEndpointBehavior>(), connectionTypeName, method.Name, string.Join(", ", requested)))
                : Failure.From(ConnectionEndpointBehaviorLog<ConnectionEndpointBehavior>.AuthenticationPropertyStored(
                    logger.ForOwner<ConnectionEndpointBehavior>(), connectionTypeName, method.Name, string.Join(", ", unexpected)));
        });

        IReadOnlyList<string> Shared(IConnectionImplementationConfiguration configuration)
            => sharedProperties is null ? [] : sharedProperties(configuration);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<IConnectionImplementationConfiguration> Bind(JsonElement configuration, ILogger logger)
    {
        var body = ReadObject(configuration, logger.ForOwner<ConnectionEndpointBehavior>());
        if (!body.HasSucceeded(out var bodyValue))
            return body.PassUp<IConnectionImplementationConfiguration>();

        // Why nulls are dropped on create: a member left out and a member sent as null both mean "not
        // supplied", so the configuration's own default applies -- the flat request read null the same way.
        var members = bodyValue!;
        foreach (var key in members.Where(member => member.Value is null).Select(member => member.Key).ToList())
            members.Remove(key);

        // A create stores nothing yet, so every key it holds is one the request states.
        return Read(members, static (_, _) => true, logger.ForOwner<ConnectionEndpointBehavior>());
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public Result<IConnectionImplementationConfiguration> Merge(
        JsonElement patch, IConnectionImplementationConfiguration existing, ILogger logger)
    {
        var changes = ReadObject(patch, logger.ForOwner<ConnectionEndpointBehavior>());
        if (!changes.HasSucceeded(out var changesValue))
            return changes.PassUp<IConnectionImplementationConfiguration>();

        var stored = Write(existing, logger.ForOwner<ConnectionEndpointBehavior>());
        if (!stored.HasSucceeded(out var storedValue))
            return stored.PassUp<IConnectionImplementationConfiguration>();

        // Read before the merge, which moves the request's values into the stored object.
        var request = changesValue!.DeepClone().AsObject();
        MergeInto(storedValue!, changesValue!);
        return Read(storedValue!, (property, key) => States(request, property, key), logger.ForOwner<ConnectionEndpointBehavior>());
    }

    /// <inheritdoc />
    [ReturnsResultCodes(90002, 91010)]
    public Result<JsonNode> Project(IConnectionImplementationConfiguration configuration, ILogger logger)
    {
        var shown = Write(configuration, logger.ForOwner<ConnectionEndpointBehavior>());
        if (!shown.HasSucceeded(out var shownValue))
            return shown.PassUp<JsonNode>();

        var settings = shownValue!;
        foreach (var shared in settings.Select(member => member.Key).Where(SharedMembers.Contains).ToList())
            settings.Remove(shared);

        MaskSecrets(configuration, settings);
        return Result<JsonNode>.Succeeded(settings);
    }

    private bool IsBindable =>
        !ConfigurationType.IsAbstract
        && !ConfigurationType.IsInterface
        && typeof(IConnectionImplementationConfiguration).IsAssignableFrom(ConfigurationType);

    [ReturnsResultCodes(20001, 60003)]
    private Result<JsonObject> ReadObject(JsonElement json, ILogger<ConnectionEndpointBehavior> logger)
    {
        if (!IsBindable)
            return Failure.From(ConnectionEndpointBehaviorLog<ConnectionEndpointBehavior>.ConfigurationTypeNotBindable(logger, ConfigurationType.Name));

        if (json.ValueKind != JsonValueKind.Object)
            return Failure.From(ConnectionEndpointBehaviorLog<ConnectionEndpointBehavior>.ConfigurationInvalid(logger, ConfigurationType.Name, "it must be a JSON object"));

        var body = JsonNode.Parse(json.GetRawText())!.AsObject();
        ApplyAliases(body);
        return Result<JsonObject>.Succeeded(body);
    }

    private void ApplyAliases(JsonObject body)
    {
        foreach (var alias in _aliases)
        {
            var legacy = body.Select(member => member.Key)
                .FirstOrDefault(key => string.Equals(key, alias.Key, StringComparison.OrdinalIgnoreCase));
            if (legacy is null)
                continue;

            var value = body[legacy];
            body.Remove(legacy);

            // Why the configuration's own name wins: a body that sends both is sending the new field on purpose.
            var target = JsonNamingPolicy.CamelCase.ConvertName(alias.Value);
            if (MatchingKey(body, target) is null)
                body[target] = value;
        }
    }

    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private Result<IConnectionImplementationConfiguration> Read(
        JsonObject body, Func<string, string, bool> requestStates, ILogger<ConnectionEndpointBehavior> logger)
    {
        IConnectionImplementationConfiguration? read;
        try
        {
            read = body.Deserialize(ConfigurationType, JsonOptions) as IConnectionImplementationConfiguration;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            return Failure.From(ConnectionEndpointBehaviorLog<ConnectionEndpointBehavior>.ConfigurationInvalid(logger, ConfigurationType.Name, ex.Message));
        }

        if (read is null)
            return Failure.From(ConnectionEndpointBehaviorLog<ConnectionEndpointBehavior>.ConfigurationInvalid(logger, ConfigurationType.Name, "the body produced no configuration"));

        foreach (var rule in _rules)
        {
            var checkedRule = rule(read, requestStates, logger);
            if (!checkedRule.IsSuccess)
                return checkedRule.PassUp<IConnectionImplementationConfiguration>();
        }

        return Result<IConnectionImplementationConfiguration>.Succeeded(read);
    }

    [ReturnsResultCodes(90002)]
    private static Result<JsonObject> Write(IConnectionImplementationConfiguration configuration, ILogger<ConnectionEndpointBehavior> logger)
    {
        var name = configuration.GetType().Name;
        try
        {
            return JsonSerializer.SerializeToNode(configuration, configuration.GetType(), JsonOptions) is JsonObject written
                ? Result<JsonObject>.Succeeded(written)
                : Failure.From(ConnectionEndpointBehaviorLog<ConnectionEndpointBehavior>.ProjectionFailed(logger, name, "it is not a JSON object"));
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
        {
            return Failure.From(ConnectionEndpointBehaviorLog<ConnectionEndpointBehavior>.ProjectionFailed(logger, name, ex.Message));
        }
    }

    private static void MergeInto(JsonObject stored, JsonObject changes)
    {
        foreach (var change in changes.ToList())
        {
            if (IsMask(change.Value))
                continue;

            var key = MatchingKey(stored, change.Key);
            if (key is not null && change.Value is JsonObject nested && stored[key] is JsonObject storedNested)
            {
                MergeInto(storedNested, nested);
                continue;
            }

            // Why remove first: a JSON node has one parent, so it leaves the change before joining the stored object.
            changes.Remove(change.Key);
            if (key is null)
                stored[change.Key] = change.Value;
            else
                stored[key] = change.Value;
        }
    }

    private void MaskSecrets(IConnectionImplementationConfiguration configuration, JsonObject shown)
    {
        foreach (var property in configuration.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var key = MatchingKey(shown, JsonNamingPolicy.CamelCase.ConvertName(property.Name));
            if (key is null)
                continue;

            if (property.GetCustomAttribute<ConnectionSecretAttribute>() is not null)
                MaskValue(shown, key);
            else if (shown[key] is JsonObject && property.GetValue(configuration) is IEnumerable<KeyValuePair<string, string?>> entries)
                shown[key] = MaskedEntries(configuration, property.Name, entries);
        }
    }

    private JsonObject MaskedEntries(
        IConnectionImplementationConfiguration configuration, string property, IEnumerable<KeyValuePair<string, string?>> entries)
    {
        var values = entries.ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.OrdinalIgnoreCase);
        IDictionary<string, string?> masked = _entryMasks.TryGetValue(property, out var mask)
            ? mask(configuration, values)
            : values.ToDictionary(
                entry => entry.Key,
                entry => string.IsNullOrEmpty(entry.Value) ? entry.Value : ConnectionSecretMask.Value,
                StringComparer.OrdinalIgnoreCase);

        var shown = new JsonObject();
        foreach (var entry in masked)
            shown[entry.Key] = entry.Value;
        return shown;
    }

    private static void MaskValue(JsonObject shown, string key)
    {
        if (shown[key] is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrEmpty(text))
            shown[key] = ConnectionSecretMask.Value;
    }

    // Whether an update's body states a key of a dictionary property. A masked value is the stored one sent back as it was shown,
    // so the request states nothing by it.
    private static bool States(JsonObject request, string property, string key)
        => MatchingKey(request, property) is { } member
           && request[member] is JsonObject entries
           && MatchingKey(entries, key) is { } entry
           && !IsMask(entries[entry]);

    private static bool IsMask(JsonNode? value) =>
        value is JsonValue text
        && text.TryGetValue<string>(out var shown)
        && string.Equals(shown, ConnectionSecretMask.Value, StringComparison.Ordinal);

    private static string? MatchingKey(JsonObject members, string name) =>
        members.Select(member => member.Key)
            .FirstOrDefault(key => string.Equals(key, name, StringComparison.OrdinalIgnoreCase));
}

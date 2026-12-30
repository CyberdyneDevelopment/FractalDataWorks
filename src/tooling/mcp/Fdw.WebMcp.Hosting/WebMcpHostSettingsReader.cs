using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.SecretManagers.Commands;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.WebMcp.Hosting;

/// <summary>
/// Reads what a host's WebMCP surface needs from its WebMcp configuration row: the header the client
/// key travels in, the key itself from the secret manager the row names, and where the address the
/// host reaches its own routes on comes from, plus how deep a tool's request may nest, which the
/// server setting <c>WebMcpToolSchemaMaxDepth</c> states.
/// </summary>
/// <remarks>
/// Read once and kept. The row is startup configuration -- an edit to it is seen after a restart, like
/// every configuration read -- and a tool call should not cost a secret-manager round trip. Nothing
/// is filled in: a row that says too little, or contradicts itself, is refused and says what is wrong.
/// </remarks>
public sealed class WebMcpHostSettingsReader
{
    private readonly IWebMcpConfigurationProvider _configurations;
    private readonly ISecretManagerProvider _secretManagers;
    private readonly IAuthenticationContextAccessor _authenticationContext;
    private readonly IEffectiveSettingsProvider _settingsProvider;
    private readonly ILogger<WebMcpHostSettingsReader> _logger;
    private WebMcpHostSettings? _settings;

    /// <summary>Initializes the reader.</summary>
    /// <param name="configurations">The WebMcp domain's configuration provider.</param>
    /// <param name="secretManagers">Resolves the secret manager a row names.</param>
    /// <param name="authenticationContext">The ambient caller, set to the platform's scope for the lookup of the manager the row names (FDW-9246).</param>
    /// <param name="settingsProvider">Resolves the server settings, here the depth a tool's request may nest.</param>
    /// <param name="logger">The logger.</param>
    public WebMcpHostSettingsReader(
        IWebMcpConfigurationProvider configurations,
        ISecretManagerProvider secretManagers,
        IAuthenticationContextAccessor authenticationContext,
        IEffectiveSettingsProvider settingsProvider,
        ILogger<WebMcpHostSettingsReader>? logger = null)
    {
        _configurations = configurations;
        _secretManagers = secretManagers;
        _authenticationContext = authenticationContext;
        _settingsProvider = settingsProvider;
        _logger = logger ?? NullLogger<WebMcpHostSettingsReader>.Instance;
    }

    /// <summary>Reads the settings, the first time from the row and after that from what was read.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The settings, or a failure naming what the row is missing or gets wrong.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<WebMcpHostSettings>> Read(CancellationToken cancellationToken = default)
    {
        if (Volatile.Read(ref _settings) is { } known)
        {
            return Result<WebMcpHostSettings>.Succeeded(known);
        }

        // Two first callers may both read; the row says the same thing to both, and the first to land
        // is the one kept.
        var read = await ReadRow(cancellationToken).ConfigureAwait(false);
        if (read.HasSucceeded(out var readValue))
        {
            Interlocked.CompareExchange(ref _settings, readValue, null);
        }

        return read;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<WebMcpHostSettings>> ReadRow(CancellationToken cancellationToken)
    {
        var name = WebMcpHosting.ConfigurationName;
        var row = (await _configurations.Get(name, cancellationToken).ConfigureAwait(false)).NoValueWhenMissing();
        if (!row.HasSucceeded(out var configuration))
            return row.PassUp<WebMcpHostSettings>();

        if (configuration is null)
        {
            return Failure.From(WebMcpLog<WebMcpHostSettingsReader>.NotConfigured(_logger, name));
        }

        if (string.IsNullOrWhiteSpace(configuration.ApiKeyHeader))
        {
            return Failure.From(WebMcpLog<WebMcpHostSettingsReader>.ConfigurationMissing(_logger, name, nameof(configuration.ApiKeyHeader)));
        }

        var clientKey = await ClientKey(name, configuration, cancellationToken).ConfigureAwait(false);
        if (!clientKey.HasSucceeded(out var clientKeyValue))
        {
            return clientKey.PassUp<WebMcpHostSettings>();
        }

        var source = SelfAddressSource(name, configuration);
        if (!source.HasSucceeded(out var sourceValue))
        {
            return source.PassUp<WebMcpHostSettings>();
        }

        var selfAddress = sourceValue is { } chosen
            ? chosen.Check(name, configuration.SelfBaseAddress, _logger)
            : Result<Uri?>.NoValue();
        if (!selfAddress.HasSucceeded(out var selfAddressValue))
        {
            return selfAddress.PassUp<WebMcpHostSettings>();
        }

        var depth = await SchemaMaxDepth(cancellationToken).ConfigureAwait(false);
        if (!depth.HasSucceeded(out var depthValue))
        {
            return depth.PassUp<WebMcpHostSettings>();
        }

        var settings = new WebMcpHostSettings(configuration.ApiKeyHeader, clientKeyValue, sourceValue, selfAddressValue, depthValue);
        WebMcpLog<WebMcpHostSettingsReader>.SettingsRead(_logger, name, settings.ApiKeyHeader,
            servesClientKey: settings.ClientApiKey is not null, selfAddressSource: settings.SelfAddressSource?.Name ?? string.Empty);
        return Result<WebMcpHostSettings>.Succeeded(settings);
    }

    /// <summary>The depth the setting states for how many lists and objects a tool's request may nest.</summary>
    /// <remarks>
    /// A setting that is absent or not positive is refused, naming it; one that cannot be read is answered with the read's own failure (FDW-8119).
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<int>> SchemaMaxDepth(CancellationToken cancellationToken)
    {
        var read = await _settingsProvider.Read<int>(SettingDefinitions.WebMcpToolSchemaMaxDepth, null, null, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } stated)
            return read.PassUp<int>();

        return stated.TryGetValue(out var depth) && depth > 0
            ? Result<int>.Succeeded(depth)
            : Failure.From(WebMcpLog<WebMcpHostSettingsReader>.SchemaMaxDepthNotSet(_logger));
    }

    /// <summary>The client key the row names, or <see langword="null"/> when it names none.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<string?>> ClientKey(
        string name,
        IWebMcpImplementationConfiguration configuration,
        CancellationToken cancellationToken)
    {
        var managerName = configuration.SecretManagerName;
        var keyName = configuration.SecretKeyName;
        if (string.IsNullOrWhiteSpace(managerName) && string.IsNullOrWhiteSpace(keyName))
        {
            return Result<string?>.NoValue();
        }

        if (string.IsNullOrWhiteSpace(managerName) || string.IsNullOrWhiteSpace(keyName))
        {
            return Failure.From(WebMcpLog<WebMcpHostSettingsReader>.ConfigurationInvalid(_logger, name,
                "SecretManagerName and SecretKeyName name the client key together; one without the other names nothing"));
        }

        return await ResolveKey(name, managerName, keyName, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The client key's value, from the secret manager and name the row gives.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<string?>> ResolveKey(
        string name,
        string managerName,
        string keyName,
        CancellationToken cancellationToken)
    {
        // The manager is the one the host's own configuration row names, a stored reference, so it is resolved, and the key it names read, in the platform's scope (FDW-9246).
        var manager = await _secretManagers.Resolve(_authenticationContext, managerName, cancellationToken).ConfigureAwait(false);
        if (!manager.HasSucceeded(out var managerValue) || managerValue is not { } secretManager)
        {
            return manager.PassUp<string?>();
        }

        var secret = await secretManager
            .ExecuteInPlatformScope(_authenticationContext, GetSecretManagerCommand.Latest(container: null, secretKey: keyName), cancellationToken)
            .ConfigureAwait(false);
        if (!secret.HasSucceeded(out var secretValue) || secretValue is not { } value)
        {
            return secret.PassUp<string?>();
        }

        using (value)
        {
            return value.GetStringValue() is { Length: > 0 } key
                ? Result<string?>.Succeeded(key)
                : Failure.From(WebMcpLog<WebMcpHostSettingsReader>.ConfigurationMissing(_logger, name, keyName));
        }
    }

    /// <summary>
    /// The source the row names for the host's own address (FDW-5721), or <see langword="null"/> when it names
    /// none and states no address, which is a host that does not serve MCP.
    /// </summary>
    /// <remarks>
    /// An address stated with no source is refused rather than read as FixedAddress: the row has to say
    /// where the address comes from, and nothing is assumed for it.
    /// </remarks>
    [ReturnsResultCodeRange(61008, 61009)]
    private Result<WebMcpSelfAddressSourceBase?> SelfAddressSource(string name, IWebMcpImplementationConfiguration configuration)
    {
        if (string.IsNullOrWhiteSpace(configuration.SelfAddressSource))
        {
            return string.IsNullOrWhiteSpace(configuration.SelfBaseAddress)
                ? Result<WebMcpSelfAddressSourceBase?>.NoValue()
                : Failure.From(WebMcpLog<WebMcpHostSettingsReader>.SelfAddressSourceNotStated(_logger, name, configuration.SelfBaseAddress));
        }

        var source = WebMcpSelfAddressSources.ByName(configuration.SelfAddressSource.Trim());
        return source.IsEmpty
            ? Failure.From(WebMcpLog<WebMcpHostSettingsReader>.SelfAddressSourceUnknown(_logger, name, configuration.SelfAddressSource))
            : Result<WebMcpSelfAddressSourceBase?>.Succeeded(source);
    }
}

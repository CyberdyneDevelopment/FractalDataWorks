using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Fdw.Services.Data.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data;

/// <summary>
/// Holds the configuration gateways by the connection each one opened.
/// </summary>
public sealed class ConfigurationGatewayProvider : IConfigurationGatewayProvider, IDatabaseGenerationCatalog
{
    private readonly ConcurrentDictionary<string, IConfigurationGateway> _gateways =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly ILogger<ConfigurationGatewayProvider> _logger;
    private readonly Func<string, Result<IConfigurationGateway>>? _build;

    /// <summary>Initializes a new instance of the <see cref="ConfigurationGatewayProvider"/> class.</summary>
    /// <param name="build">Builds the gateway for a declared connection, on first request.</param>
    /// <param name="logger">The logger.</param>
    /// <remarks>
    /// Why the gateways are built on first request rather than when the domain registers: a gateway
    /// needs its connection's factory, and registration runs collections in category order,
    /// which puts ConfigurationGateway ahead of Connection. Building on demand means registration
    /// has finished before any gateway is needed, so no host has to know that order.
    /// </remarks>
    public ConfigurationGatewayProvider(
        Func<string, Result<IConfigurationGateway>>? build = null,
        ILogger<ConfigurationGatewayProvider>? logger = null)
    {
        _build = build;
        _logger = logger ?? NullLogger<ConfigurationGatewayProvider>.Instance;
    }

    /// <inheritdoc />
    /// <inheritdoc/>
    /// <remarks>Read from the collection that declares it, where a host changes it at registration (FDW-4254).</remarks>
    public int KeyChunkSize => ConfigurationGatewayTypes.KeyChunkSize;

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Result<IConfigurationGateway> Get(string connectionName)
    {
        if (string.IsNullOrWhiteSpace(connectionName))
            return Failure.From(ConfigurationGatewayProviderLog<ConfigurationGatewayProvider>.ConnectionNameMissing(_logger));

        if (_gateways.TryGetValue(connectionName, out var gateway))
            return Result<IConfigurationGateway>.Succeeded(gateway);

        if (_build is not null)
        {
            var built = _build(connectionName);
            if (built.HasSucceeded(out var builtValue) && builtValue is not null)
            {
                _gateways.TryAdd(connectionName, builtValue);
                return Result<IConfigurationGateway>.Succeeded(_gateways[connectionName]);
            }

            if (!built.IsSuccess)
                return built;
        }

        return
            Failure.From(DataServiceResultCodes.ByName("NoConfigurationGateway"),
                _logger, ResultDetails.Create("ConnectionName", connectionName, "Registered", Held()));
    }

    /// <inheritdoc />
    [ReturnsResultCodes(21804, 21805, 41763)]
    public Result Register(IConfigurationGateway gateway)
    {
        if (gateway is null)
            return Failure.From(ConfigurationGatewayProviderLog<ConfigurationGatewayProvider>.GatewayNull(_logger));

        if (string.IsNullOrWhiteSpace(gateway.ConnectionName))
            return Failure.From(ConfigurationGatewayProviderLog<ConfigurationGatewayProvider>.GatewayNamesNoConnection(_logger, gateway.GetType().Name));

        if (!_gateways.TryAdd(gateway.ConnectionName, gateway))
            return Failure.From(DataServiceResultCodes.ByName("ConfigurationGatewayAlreadyRegistered"), _logger,
                ResultDetails.Create("ConnectionName", gateway.ConnectionName));

        ConfigurationGatewayProviderLog<ConfigurationGatewayProvider>.GatewayRegistered(_logger, gateway.ConnectionName, gateway.GetType().Name);
        return Result.Succeeded();
    }

    /// <inheritdoc/>
    public IReadOnlyList<IDatabaseGenerationSource> Sources() => [.. _gateways.Values.OfType<IDatabaseGenerationSource>()];

    private string Held()
        => _gateways.IsEmpty
            ? "(none)"
            : string.Join(", ", _gateways.Keys.OrderBy(k => k, StringComparer.Ordinal));
}

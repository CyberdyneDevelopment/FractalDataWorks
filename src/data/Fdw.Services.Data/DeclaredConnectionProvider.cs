using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Abstractions.DocumentRecords;
using Fdw.Services.Data.Configuration;
using Fdw.Services.Data.Logging;
using Fdw.Services.SecretManagers.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data;

/// <summary>
/// Builds the connections the host declares in its <c>configurationSchema.json</c>, the same way the configuration
/// gateway builds the one it opens.
/// </summary>
/// <remarks>
/// It resolves the connection kind's FACTORY and builds the kind's own implementation provider from it and the secret managers the schema
/// declares, as <see cref="ConfigurationGatewayTypes"/> does for a gateway: one path for every host, and a declared connection that needs a
/// secret reads it from a manager the schema declares. Nothing is cached; the connection wraps a driver that pools underneath.
/// </remarks>
public sealed class DeclaredConnectionProvider : IDeclaredConnectionProvider, IDeclaredDocumentRecordConnectionProvider
{
    private readonly ConfigurationSchema _schema;
    private readonly IServiceProvider _services;
    private readonly ISecretManagerProvider _secretManagers;
    private readonly ILoggerFactory? _loggerFactory;
    private readonly ILogger<DeclaredConnectionProvider> _logger;

    /// <summary>Initializes a new instance of the <see cref="DeclaredConnectionProvider"/> class.</summary>
    /// <param name="schema">The host's bound <c>configurationSchema.json</c>.</param>
    /// <param name="services">Supplies the factory registered for each connection kind.</param>
    /// <param name="secretManagers">The secret managers the schema declares; empty when it declares none.</param>
    /// <param name="loggerFactory">Where the kinds' providers log their refusals.</param>
    /// <param name="logger">The logger.</param>
    public DeclaredConnectionProvider(
        ConfigurationSchema schema,
        IServiceProvider services,
        ISecretManagerProvider secretManagers,
        ILoggerFactory? loggerFactory,
        ILogger<DeclaredConnectionProvider>? logger = null)
    {
        _schema = schema;
        _services = services;
        _secretManagers = secretManagers;
        _loggerFactory = loggerFactory;
        _logger = logger ?? NullLogger<DeclaredConnectionProvider>.Instance;
    }

    /// <inheritdoc />
    public IReadOnlyList<IConnectionImplementationConfiguration> Declared => [.. _schema.Connections];

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IDataConnection>> Get(string connectionName, CancellationToken cancellationToken = default)
    {
        var created = await Open(connectionName, cancellationToken).ConfigureAwait(false);
        if (!created.HasSucceeded(out var createdValue))
            return created.PassUp<IDataConnection>();

        if (createdValue is not IDataConnection connection)
            return Failure.From(ConfigurationGatewayLog<DeclaredConnectionProvider>.ConnectionCreationFailed(
                    _logger, connectionName, "the factory built a connection that is not an IDataConnection"));

        return Result<IDataConnection>.Succeeded(connection);
    }

    /// <inheritdoc />
    public bool Declares(string connectionName) => ConnectionPurposeDeclaration.Declares(_schema, connectionName);

    /// <inheritdoc />
    public bool ServesDocumentRecords(string connectionName) => ConnectionPurposeDeclaration.ServesDocumentRecords(_schema, connectionName);

    // Explicit, as both interfaces have a Get by name. The purpose is checked first: nothing is opened for a connection the host does not list.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<IDocumentRecordConnection>> IDeclaredDocumentRecordConnectionProvider.Get(string connectionName, CancellationToken cancellationToken)
    {
        if (!ServesDocumentRecords(connectionName))
            return Failure.From(ConnectionPurposeDeclarationLog<DeclaredConnectionProvider>.NotForDocumentRecords(_logger, connectionName));

        var opened = await Open(connectionName, cancellationToken).ConfigureAwait(false);
        if (!opened.HasSucceeded(out var openedValue) || openedValue is not { } connection)
            return opened.PassUp<IDocumentRecordConnection>();

        return DocumentRecordConnections.Of(connection) is { } records
            ? Result<IDocumentRecordConnection>.Succeeded(records)
            : Failure.From(
                ConnectionPurposeDeclarationLog<DeclaredConnectionProvider>.KeepsNoDocumentRecords(_logger, connectionName, connection.GetType().Name));
    }

    // The declared connection, built by its kind's own provider.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IGenericConnection>> Open(string connectionName, CancellationToken cancellationToken)
    {
        var declared = _schema.Connections.FirstOrDefault(
            c => string.Equals(c.Name, connectionName, StringComparison.OrdinalIgnoreCase));
        if (declared is null)
            return Failure.From(
                ConfigurationGatewayProviderLog<DeclaredConnectionProvider>.ConnectionNotDeclared(_logger, connectionName));

        var factory = FactoryFor(connectionName, declared);
        if (!factory.HasSucceeded(out var factoryValue))
            return factory.PassUp<IGenericConnection>();

        var provider = ProviderFor(connectionName, declared, factoryValue!);
        if (!provider.HasSucceeded(out var providerValue) || providerValue is not { } connectionProvider)
            return provider.PassUp<IGenericConnection>();

        // The factory's own failure already names what went wrong; it travels unchanged.
        return await connectionProvider.Create(declared, cancellationToken).ConfigureAwait(false);
    }

    // The kind's own provider, built from its factory and the declared secret managers, or why the kind cannot build one.
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 99999)]
    private Result<Fdw.Services.Abstractions.IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>> ProviderFor(
        string connectionName, IConnectionImplementationConfiguration declared, IConnectionFactory factory)
        => ConnectionTypes.ByName(declared.Implementation).ImplementationProvider(factory, _secretManagers, _loggerFactory);

    // The factory registered for the declared connection's kind, or why there is none.
    [ReturnsResultCodeRange(61024, 61026)]
    private Result<IConnectionFactory> FactoryFor(string connectionName, IConnectionImplementationConfiguration declared)
    {
        if (string.IsNullOrWhiteSpace(declared.Implementation))
            return Failure.From(ConfigurationGatewayProviderLog<DeclaredConnectionProvider>.ConnectionDeclaresNoKind(_logger, connectionName));

        var connectionType = ConnectionTypes.ByName(declared.Implementation);
        if (ReferenceEquals(connectionType, ConnectionTypes.NotFound))
            return Failure.From(ConfigurationGatewayProviderLog<DeclaredConnectionProvider>.ConnectionKindNotRegistered(_logger, connectionName, declared.Implementation));

        if (_services.GetService(connectionType.FactoryType) is not IConnectionFactory factory)
            return Failure.From(ConfigurationGatewayProviderLog<DeclaredConnectionProvider>.ConnectionFactoryUnavailable(_logger, connectionName, connectionType.FactoryType.Name));

        return Result<IConnectionFactory>.Succeeded(factory);
    }
}

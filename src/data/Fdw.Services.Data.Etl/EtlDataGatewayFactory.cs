using Fdw.Abstractions;
using Fdw.Configuration;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Execution;
using Fdw.Services.Data.Limits;
using Fdw.Services.Data.Logging;
using Fdw.Services.Data.Transformations;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Conventions;

namespace Fdw.Services.Data.Etl;

/// <summary>
/// Factory for the data gateway this framework ships.
/// </summary>
/// <remarks>
/// Why a factory and not a provider holding a captured instance: <see cref="Build"/> builds a
/// brand new gateway on every call, so there is nothing to be captive. The factory itself is
/// registered singleton -- it holds only the other singleton-safe pieces a gateway is built from
/// -- and what it produces is never singleton, never shared, never held across an ask.
/// <see cref="MainDataGatewayProvider"/> is the thin thing that calls this.
/// </remarks>
public sealed class EtlDataGatewayFactory : IDataGatewayFactory
{
    private readonly IDataConnectionProvider _connectionProvider;
    private readonly IPlatformConnectionProvider _platformConnections;
    private readonly IDataSetConfigurationProvider _dataSetProvider;
    private readonly IDomainConfigurationProvider<IDataStoreImplementationConfiguration> _dataStoreConfigProvider;
    private readonly IFrameworkAuthorizationService? _authorizationService;
    private readonly IDataStoreProvider? _dataStoreProvider;
    private readonly DataGatewayResultCache? _cache;
    private readonly IAuthenticationContextAccessor? _authenticationContextAccessor;
    private readonly IConnectionConfigurationProvider? _connectionConfigProvider;
    private readonly IConfigurationGatewayProvider? _configurationGateways;
    private readonly IGraphDataSetRunner? _graphRunner;
    private readonly ISystemRoleConfiguration? _systemRoles;
    private readonly IConnectionTenants? _connectionTenants;
    private readonly IConnectionLimitResolver _limitResolver;
    private readonly ConnectionLimitCounterStore _counters;
    private readonly FieldMappingTransformationResolver _fieldTransformations;
    private readonly Fdw.Data.Abstractions.IInMemoryJoinPolicy _joinPolicy;
    private readonly FederationSettings _federation;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<EtlDataGatewayFactory> _logger;

    /// <summary>Initializes a new instance of the <see cref="EtlDataGatewayFactory"/> class.</summary>
    public EtlDataGatewayFactory(
        IDataConnectionProvider connectionProvider,
        IPlatformConnectionProvider platformConnections,
        IDataSetConfigurationProvider dataSetProvider,
        IDomainConfigurationProvider<IDataStoreImplementationConfiguration> dataStoreConfigProvider,
        IConnectionLimitResolver limitResolver,
        ConnectionLimitCounterStore counters,
        FieldMappingTransformationResolver fieldTransformations,
        Fdw.Data.Abstractions.IInMemoryJoinPolicy joinPolicy,
        // Required: the registered settings a Federated data set that states no strategy reads under (FDW-6806, FDW-8481).
        FederationSettings federation,
        IFrameworkAuthorizationService? authorizationService = null,
        IDataStoreProvider? dataStoreProvider = null,
        DataGatewayResultCache? cache = null,
        IAuthenticationContextAccessor? authenticationContextAccessor = null,
        IConnectionConfigurationProvider? connectionConfigProvider = null,
        ILoggerFactory? loggerFactory = null,
        ILogger<EtlDataGatewayFactory>? logger = null,
        IConfigurationGatewayProvider? configurationGateways = null,
        IGraphDataSetRunner? graphRunner = null,
        ISystemRoleConfiguration? systemRoles = null,
        IConnectionTenants? connectionTenants = null)
    {
        _connectionProvider = connectionProvider;
        _platformConnections = platformConnections;
        _dataSetProvider = dataSetProvider;
        _dataStoreConfigProvider = dataStoreConfigProvider;
        _limitResolver = limitResolver;
        _counters = counters;
        _fieldTransformations = fieldTransformations;
        _joinPolicy = joinPolicy;
        _federation = federation;
        _authorizationService = authorizationService;
        _dataStoreProvider = dataStoreProvider;
        _cache = cache;
        _authenticationContextAccessor = authenticationContextAccessor;
        _connectionConfigProvider = connectionConfigProvider;
        _configurationGateways = configurationGateways;
        _graphRunner = graphRunner;
        _systemRoles = systemRoles;
        _connectionTenants = connectionTenants;
        _loggerFactory = loggerFactory ?? NullLoggerFactory.Instance;
        _logger = logger ?? NullLogger<EtlDataGatewayFactory>.Instance;
    }

    private EtlDataGateway Build(MainDataGatewayConfiguration configuration)
        => new(
            _loggerFactory,
            _connectionProvider,
            _platformConnections,
            _dataSetProvider,
            _dataStoreConfigProvider,
            _limitResolver,
            _counters,
            _fieldTransformations,
            _authorizationService,
            _dataStoreProvider,
            _cache,
            configuration,
            _authenticationContextAccessor,
            _connectionConfigProvider,
            _configurationGateways,
            _graphRunner,
            federation: _federation,
            joinPolicy: _joinPolicy,
            systemRoles: _systemRoles,
            connectionTenants: _connectionTenants);

    /// <inheritdoc />
    [ReturnsResultCodes(61035)]
    public Result<IGenericService> Create(IServiceConfiguration configuration)
        => Create((IGenericConfiguration)configuration);

    /// <inheritdoc />
    [ReturnsResultCodes(61035)]
    public Result<IGenericService> Create(IGenericConfiguration configuration)
        => configuration is MainDataGatewayConfiguration typed
            ? Result<IGenericService>.Succeeded(Build(typed))
            : Failure.From(DataGatewayProviderLog<EtlDataGatewayFactory>.ConfigurationTypeMismatch(
                    _logger, configuration?.GetType().Name ?? LogPlaceholders.Null));

    /// <inheritdoc />
    [ReturnsResultCodes(61035, 91010)]
    public Result<T> Create<T>(IGenericConfiguration configuration) where T : IGenericService
    {
        var result = Create(configuration);
        if (!result.HasSucceeded(out var resultValue))
        {
            return result.PassUp<T>();
        }

        return resultValue is T typed
            ? Result<T>.Succeeded(typed)
            : result.PassUp<T>();
    }
}

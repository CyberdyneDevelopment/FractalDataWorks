using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Abstractions.Caching;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Abstractions.Purposes;
using Fdw.Services.Connections.Logging;
using Fdw.Services.Connections.Results;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections;

/// <summary>Refuses a connection a grant or the host's file gives a purpose (FDW-10801), or one that serves the platform's own rows (FDW-10819).</summary>
/// <remarks>
/// <para>
/// The grants are read in the system context, because <c>tenant.ConnectionGrantConfiguration</c> shows a tenant only its own: a connection granted to one
/// tenant is refused to every other as well. The answer says that the connection serves a purpose and never whom it is granted to.
/// </para>
/// <para>
/// The platform's own rows are in the data stores that each <see cref="IOperationalStores"/> gives. A name is a data store's within its tenant only, so the
/// store of a platform tenant counts; where no platform tenant has one of the name, every store of the name counts.
/// </para>
/// <para>
/// A read is kept in the configuration gateway's cache for <see cref="GrantsKeptFor"/>. A read that failed is never kept, and it refuses the connection. A rename and a new name read anew.
/// </para>
/// </remarks>
public sealed class ConnectionPurposeGate : IConnectionPurposeGate, IConnectionNameGate
{
    private const string GrantPath = "tenant";
    private const string GrantContainer = "ConnectionGrantConfiguration";
    private const string ConnectionPath = "conn";
    private const string ConnectionContainer = "Connection";
    private const string DataStorePath = "data";
    private const string DataStoreContainer = "DataStore";

    /// <summary>
    /// Gets or sets how long a read of a connection's grants may be given again. A deployment sets it before the host starts. A grant made on another host is
    /// seen within this time.
    /// </summary>
    public static TimeSpan GrantsKeptFor { get; set; } = TimeSpan.FromSeconds(4);

    private readonly IConfigurationGatewayProvider _gateways;
    private readonly string _dataStoreName;
    private readonly IDeclaredDocumentRecordConnectionProvider _declared;
    private readonly IDeclaredConnectionProvider _hostConnections;
    private readonly Lazy<IConnectionConfigurationProvider> _connections;
    private readonly IReadOnlyList<IOperationalStores> _operational;
    private readonly IAuthenticationContextAccessor _accessor;
    private readonly ILogger<ConnectionPurposeGate> _logger;

    /// <summary>Initializes a new instance of the <see cref="ConnectionPurposeGate"/> class.</summary>
    /// <param name="gateways">The provider of the configuration gateways.</param>
    /// <param name="dataStoreName">The data store the connection and grant tables live in.</param>
    /// <param name="declared">The purposes the host's file gives its connections.</param>
    /// <param name="hostConnections">The connections the host's file declares.</param>
    /// <param name="connections">The stored connections. Lazy, because their provider asks this gate.</param>
    /// <param name="operational">The data stores the platform keeps its own rows in.</param>
    /// <param name="accessor">The caller's authentication context, set to the system's for the read alone.</param>
    /// <param name="logger">The logger.</param>
    public ConnectionPurposeGate(
        IConfigurationGatewayProvider gateways,
        string dataStoreName,
        IDeclaredDocumentRecordConnectionProvider declared,
        IDeclaredConnectionProvider hostConnections,
        Lazy<IConnectionConfigurationProvider> connections,
        IEnumerable<IOperationalStores> operational,
        IAuthenticationContextAccessor accessor,
        ILogger<ConnectionPurposeGate>? logger = null)
    {
        _gateways = gateways;
        _dataStoreName = dataStoreName;
        _declared = declared;
        _hostConnections = hostConnections;
        _connections = connections;
        _operational = [.. operational];
        _accessor = accessor;
        _logger = logger ?? NullLogger<ConnectionPurposeGate>.Instance;
    }

    /// <inheritdoc/>
    /// <remarks>A schema that does not declare <c>conn.Connection</c> has no stored connection to refuse, so nothing is asked of it.</remarks>
    public IGenericResult Declared()
    {
        var gateway = _gateways.Get(_dataStoreName);
        if (gateway.IsFailure || gateway.Value is not { } store)
        {
            return gateway;
        }

        var paths = Paths(store);
        return !Holds(paths, ConnectionPath, ConnectionContainer) || Holds(paths, GrantPath, GrantContainer)
            ? GenericResult.Success()
            : GenericResult.Failure(ConnectionPurposeLog.GrantsNotDeclared(_logger, _dataStoreName));
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Admit(string connectionName, CancellationToken cancellationToken = default)
    {
        var purpose = await Purpose(connectionName, useCache: true, cancellationToken).ConfigureAwait(false);
        return purpose.IsFailure || string.IsNullOrEmpty(purpose.Value)
            ? purpose
            : GenericResult.Failure(
                ConnectionsResultCodes.ByName("ConnectionServesPurpose"),
                _logger,
                ResultDetails.Create("name", connectionName, "purpose", purpose.Value));
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> AdmitRename(string connectionName, string newName, CancellationToken cancellationToken = default)
    {
        var purpose = await Purpose(connectionName, useCache: false, cancellationToken).ConfigureAwait(false);
        return purpose.IsFailure || string.IsNullOrEmpty(purpose.Value)
            ? purpose
            : GenericResult.Failure(
                ConnectionsResultCodes.ByName("ConnectionKeepsItsName"),
                _logger,
                ResultDetails.Create("name", connectionName, "purpose", purpose.Value, "newName", newName));
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> AdmitName(string connectionName, CancellationToken cancellationToken = default)
    {
        var purpose = await Granted(connectionName, useCache: false, cancellationToken).ConfigureAwait(false);
        return purpose.IsFailure || string.IsNullOrEmpty(purpose.Value)
            ? purpose
            : GenericResult.Failure(
                ConnectionsResultCodes.ByName("ConnectionNameGranted"),
                _logger,
                ResultDetails.Create("name", connectionName, "purpose", purpose.Value));
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Admit(Guid connectionId, CancellationToken cancellationToken = default)
    {
        var rows = await Current<ConnectionNameConfiguration>(
            ConnectionPath, ConnectionContainer, nameof(ConnectionNameConfiguration.Id), connectionId, useCache: true, cancellationToken).ConfigureAwait(false);
        if (rows.IsFailure || rows.Value is not { } found)
        {
            return rows;
        }

        return found.Count == 0
            ? GenericResult.Success()
            : await Admit(found[0].Name, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<bool>> HoldsPlatformRows(Guid connectionId, CancellationToken cancellationToken = default)
    {
        var serving = await PlatformStoresOn(connectionId, cancellationToken).ConfigureAwait(false);
        return serving.IsFailure || serving.Value is not { } stores
            ? serving.ToNewResult<bool>()
            : GenericResult<bool>.Success(stores.Count > 0);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> AdmitOwnData(Guid connectionId, Guid? dataStoreId = null, CancellationToken cancellationToken = default)
    {
        var serving = await PlatformStoresOn(connectionId, cancellationToken).ConfigureAwait(false);
        if (serving.IsFailure || serving.Value is not { } stores)
        {
            return serving;
        }

        if (stores.Count == 0 || stores.Any(store => store.Id == dataStoreId))
        {
            return GenericResult.Success();
        }

        var names = await Current<ConnectionNameConfiguration>(
            ConnectionPath, ConnectionContainer, nameof(ConnectionNameConfiguration.Id), connectionId, useCache: true, cancellationToken).ConfigureAwait(false);
        return names.IsFailure || names.Value is not { } found
            ? names
            : GenericResult.Failure(
                ConnectionsResultCodes.ByName("ConnectionHoldsPlatformRows"),
                _logger,
                ResultDetails.Create("name", found.Count == 0 ? $"{connectionId:D}" : found[0].Name));
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<IReadOnlyList<IConnectionImplementationConfiguration>>> PlatformConnections(CancellationToken cancellationToken = default)
    {
        var serving = await PlatformStores("asked for", cancellationToken).ConfigureAwait(false);
        if (serving.IsFailure || serving.Value is not { } stores)
        {
            return serving.ToNewResult<IReadOnlyList<IConnectionImplementationConfiguration>>();
        }

        List<IConnectionImplementationConfiguration> held = [.. _hostConnections.Declared];
        foreach (var connectionId in stores.Select(store => store.ConnectionId).OfType<Guid>().Distinct())
        {
            using var system = new SystemAuthenticationContextScope(_accessor);
            var read = await _connections.Value.Get(
                connectionId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
            if (read.IsFailure || read.Value is not { } connection)
            {
                return GenericResult<IReadOnlyList<IConnectionImplementationConfiguration>>.Failure(
                    ConnectionPurposeLog.OperationalStoresNotRead(_logger, $"{connectionId:D}", read.NoValueReason().Message));
            }

            held.Add(connection);
        }

        return GenericResult<IReadOnlyList<IConnectionImplementationConfiguration>>.Success(held);
    }

    // The platform's data stores that the connection serves.
    private async Task<IGenericResult<IReadOnlyList<DataStoreConnectionConfiguration>>> PlatformStoresOn(Guid connectionId, CancellationToken cancellationToken)
    {
        var stores = await PlatformStores($"{connectionId:D}", cancellationToken).ConfigureAwait(false);
        return stores.IsFailure || stores.Value is not { } found
            ? stores
            : GenericResult<IReadOnlyList<DataStoreConnectionConfiguration>>.Success([.. found.Where(row => row.ConnectionId == connectionId)]);
    }

    // The platform's stored data stores. The refusal of a read that failed tells which connection was asked for.
    private async Task<IGenericResult<IReadOnlyList<DataStoreConnectionConfiguration>>> PlatformStores(string asked, CancellationToken cancellationToken)
    {
        var gateway = _gateways.Get(_dataStoreName);
        if (gateway.IsFailure || gateway.Value is not { } store)
        {
            return gateway.ToNewResult<IReadOnlyList<DataStoreConnectionConfiguration>>();
        }

        // A schema that does not declare data.DataStore has no stored data store, and a store the host declares has no stored connection.
        if (_operational.Count == 0 || !Holds(Paths(store), DataStorePath, DataStoreContainer))
        {
            return GenericResult<IReadOnlyList<DataStoreConnectionConfiguration>>.Success([]);
        }

        var serving = new List<DataStoreConnectionConfiguration>();
        foreach (var part in _operational)
        {
            var names = await NamesOf(part, cancellationToken).ConfigureAwait(false);
            if (names.IsFailure || names.Value is not { } stored)
            {
                return GenericResult<IReadOnlyList<DataStoreConnectionConfiguration>>.Failure(
                    ConnectionPurposeLog.OperationalStoresNotRead(_logger, asked, names.NoValueReason().Message));
            }

            foreach (var name in stored.Where(given => !store.DataStores.Any(
                declared => declared.DeclaredByHost && string.Equals(declared.Name, given, StringComparison.OrdinalIgnoreCase))))
            {
                var rows = await Current<DataStoreConnectionConfiguration>(
                    DataStorePath, DataStoreContainer, nameof(DataStoreConnectionConfiguration.Name), name, useCache: true, cancellationToken).ConfigureAwait(false);
                if (rows.IsFailure || rows.Value is not { } found)
                {
                    return rows;
                }

                var platform = found.Where(row => PlatformTenants.Owns(row.TenantId)).ToList();
                serving.AddRange(platform.Count > 0 ? platform : found);
            }
        }

        return GenericResult<IReadOnlyList<DataStoreConnectionConfiguration>>.Success(serving);
    }

    private async Task<IGenericResult<IReadOnlyList<string>>> NamesOf(IOperationalStores part, CancellationToken cancellationToken)
    {
        using var system = new SystemAuthenticationContextScope(_accessor);
        return await part.Names(cancellationToken).ConfigureAwait(false);
    }

    // The paths the host's schema declares in the configuration data store.
    private List<IDataNodePath> Paths(IConfigurationGateway store)
        => [.. store.DataStores
            .Where(declared => string.Equals(declared.Name, _dataStoreName, StringComparison.Ordinal))
            .SelectMany(declared => declared.Paths)];

    private static bool Holds(IReadOnlyList<IDataNodePath> paths, string path, string container)
        => paths.Any(declared => string.Equals(declared.Name, path, StringComparison.Ordinal)
            && declared.Containers.Any(held => string.Equals(held.Name, container, StringComparison.Ordinal)));

    // The purposes a connection serves, or the empty text when it serves none.
    private async Task<IGenericResult<string>> Purpose(string connectionName, bool useCache, CancellationToken cancellationToken)
    {
        if (_declared.ServesDocumentRecords(connectionName))
        {
            return GenericResult<string>.Success(ConnectionPurposes.ByName("DocumentRecords").Name);
        }

        return await Granted(connectionName, useCache, cancellationToken).ConfigureAwait(false);
    }

    // The purposes the current grants of a connection's name give it, or the empty text when there is no such grant.
    private async Task<IGenericResult<string>> Granted(string connectionName, bool useCache, CancellationToken cancellationToken)
    {
        var grants = await Current<ConnectionGrantPurposeConfiguration>(
            GrantPath, GrantContainer, nameof(ConnectionGrantPurposeConfiguration.ConnectionName), connectionName, useCache, cancellationToken).ConfigureAwait(false);
        return grants.IsFailure || grants.Value is not { } granted
            ? grants.ToNewResult<string>()
            : GenericResult<string>.Success(string.Join(", ", granted.Select(grant => grant.Purpose).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)));
    }

    // The current rows of a container whose field equals the value, read as the system.
    private async Task<IGenericResult<IReadOnlyList<TRow>>> Current<TRow>(
        string path, string container, string field, object value, bool useCache, CancellationToken cancellationToken)
        where TRow : class
    {
        var gateway = _gateways.Get(_dataStoreName);
        if (gateway.IsFailure || gateway.Value is not { } store)
        {
            return GenericResult<IReadOnlyList<TRow>>.Failure(ConnectionPurposeLog.ReadFailed(_logger, $"{value}", gateway.NoValueReason().Message));
        }

        var command = new QueryCommand<TRow>
        {
            Metadata = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) { [CachePolicy.CacheDurationKey] = GrantsKeptFor },
            Filter = new FilterExpression
            {
                Root = new FilterGroup
                {
                    Operator = LogicalOperator.And,
                    Nodes =
                    [
                        new FilterCondition { PropertyName = field, Operator = FilterOperators.ByName("Equal"), Value = value },
                        new FilterCondition { PropertyName = "IsCurrent", Operator = FilterOperators.ByName("Equal"), Value = true },
                        new FilterCondition { PropertyName = "IsDeleted", Operator = FilterOperators.ByName("Equal"), Value = false },
                    ]
                }
            }
        };

        using var system = new SystemAuthenticationContextScope(_accessor);
        var rows = await store.Execute<IEnumerable<TRow>>(command, new DataStoreTarget(_dataStoreName, path, container), useCache, cancellationToken).ConfigureAwait(false);
        return rows.IsSuccess && rows.Value is { } read
            ? GenericResult<IReadOnlyList<TRow>>.Success([.. read])
            : GenericResult<IReadOnlyList<TRow>>.Failure(ConnectionPurposeLog.ReadFailed(_logger, $"{value}", rows.NoValueReason().Message));
    }
}

using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.EtlGateway;

/// <summary>The ETL gateway (FDW-1479). See <see cref="IEtlGateway"/>.</summary>
public sealed class EtlGatewayService : IEtlGateway
{
    private readonly IDomainConfigurationProvider<IDataStoreImplementationConfiguration> _dataStores;
    private readonly IDataConnectionProvider _connections;
    private readonly IPlatformConnectionProvider _platformConnections;
    private readonly IDeclaredConnectionProvider _declaredConnections;
    private readonly IDataStoreProvider _dataStoreProvider;
    private readonly IConnectionPurposeGate _purposes;
    private readonly IAuthenticationContextAccessor? _authentication;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="EtlGatewayService"/> class.</summary>
    /// <param name="dataStores">The data store configurations, read by name.</param>
    /// <param name="connections">Supplies the connection a data store reaches its data by.</param>
    /// <param name="platformConnections">Supplies the connection of a stored data store the platform keeps its own rows in, to maintain it (FDW-10819).</param>
    /// <param name="declaredConnections">Supplies the connection of a data store the host declares.</param>
    /// <param name="dataStoreProvider">Says whether a data store is declared by the host. Required: a guard that can be left out is no guard.</param>
    /// <param name="purposes">Refuses a data store whose connection is granted for a purpose (FDW-10801).</param>
    /// <param name="authentication">Supplies the caller whose roles are checked.</param>
    /// <param name="logger">The logger.</param>
    public EtlGatewayService(
        IDomainConfigurationProvider<IDataStoreImplementationConfiguration> dataStores,
        IDataConnectionProvider connections,
        IPlatformConnectionProvider platformConnections,
        IDeclaredConnectionProvider declaredConnections,
        IDataStoreProvider dataStoreProvider,
        IConnectionPurposeGate purposes,
        IAuthenticationContextAccessor? authentication = null,
        ILogger<EtlGatewayService>? logger = null)
    {
        _dataStores = dataStores;
        _connections = connections;
        _platformConnections = platformConnections;
        _declaredConnections = declaredConnections;
        _dataStoreProvider = dataStoreProvider;
        _purposes = purposes;
        _authentication = authentication;
        _logger = logger ?? NullLogger<EtlGatewayService>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult<T>> Execute<T>(IScriptedDataCommand<T> command, string dataStore, CancellationToken cancellationToken = default)
    {
        var description = $"{command.CommandType} script";
        var admitted = await Admit(description, command.FirstProblem(), dataStore, onHostStores: false, cancellationToken).ConfigureAwait(false);
        if (admitted.IsFailure)
        {
            return admitted.ToNewResult<T>();
        }

        if (Capable<IScriptedDataConnection>(admitted.Value.Connection) is not { } scripted)
        {
            return GenericResult<T>.Failure(EtlGatewayLog.NotSupported(_logger, dataStore, description));
        }

        // A script is arbitrary text, so it runs only on a connection that keeps it inside its own database (FDW-10829).
        if (scripted is not ILimitsScripts limits)
        {
            return GenericResult<T>.Failure(EtlGatewayLog.ScriptsNotLimited(_logger, dataStore, description));
        }

        var limited = limits.ScriptsAreLimited();
        return limited.IsFailure
            ? limited.ToNewResult<T>()
            : await Run(description, dataStore, admitted.Value.ConnectionId, () => scripted.Execute(command, cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<MaintenanceOutcome>> Execute(IMaintenanceCommand command, string dataStore, CancellationToken cancellationToken = default)
    {
        var description = $"{command.CommandType} maintenance command";
        var admitted = await Admit(description, command.FirstProblem(), dataStore, onHostStores: true, cancellationToken).ConfigureAwait(false);
        if (admitted.IsFailure)
        {
            return admitted.ToNewResult<MaintenanceOutcome>();
        }

        return Capable<IMaintainedDataConnection>(admitted.Value.Connection) is { } maintained
            ? await Run(description, dataStore, admitted.Value.ConnectionId, () => maintained.Execute(command, cancellationToken)).ConfigureAwait(false)
            : GenericResult<MaintenanceOutcome>.Failure(EtlGatewayLog.MaintenanceNotSupported(_logger, dataStore, description));
    }

    // The checks every command passes before its store's connection is used. Scripts and maintenance commands differ in one: whether the
    // command runs on a store of the platform, declared by the host or stored.
    private async Task<IGenericResult<(Guid? ConnectionId, IDataConnection Connection)>> Admit(
        string description, IGenericMessage? problem, string dataStore, bool onHostStores, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(dataStore))
        {
            return Refusal(EtlGatewayLog.CommandInvalid(_logger, string.Empty, description, "the data store's name is required"));
        }

        if (problem is not null)
        {
            return Refusal(EtlGatewayLog.CommandInvalid(_logger, dataStore, description, problem.Message));
        }

        // Before the role: a connection granted for a purpose is refused to every role, and the answer says so (FDW-10801).
        var purpose = await AdmitPurpose(dataStore, cancellationToken).ConfigureAwait(false);
        if (purpose.IsFailure)
        {
            return purpose.ToNewResult<(Guid?, IDataConnection)>();
        }

        // Why a role and not the system context: a script is arbitrary text and a maintenance command deletes rows and holds locks, so
        // each is run on behalf of a person or a run that holds the data engineer role, never on the platform's own authority.
        if (!HoldsTheRole())
        {
            return Refusal(EtlGatewayLog.RoleRequired(_logger, dataStore, description, ScriptRoles.DataEngineer));
        }

        // Why a script is refused on a host store: the store holds the configuration, identity and operations the host runs on, and a script
        // is arbitrary text. A maintenance command runs there (FDW-10210), for the global tenant alone (FDW-10466).
        var declaration = await HostDeclaration(dataStore, cancellationToken).ConfigureAwait(false);
        if (declaration.IsFailure)
        {
            return Refusal(EtlGatewayLog.StoreLookupFailed(_logger, dataStore, description, declaration.CurrentMessage));
        }

        if (!declaration.Value)
        {
            return await AdmitStored(description, dataStore, onHostStores, cancellationToken).ConfigureAwait(false);
        }

        if (!onHostStores)
        {
            return Refusal(EtlGatewayLog.HostStoreRefused(_logger, dataStore, description));
        }

        return HostStoreMaintenance.May(_authentication?.Current)
            ? await ResolveDeclared(dataStore, cancellationToken).ConfigureAwait(false)
            : Refusal(EtlGatewayLog.GlobalTenantRequired(_logger, description, HostStoreMaintenance.Refusal(dataStore)));
    }

    // A stored data store the platform keeps its own rows in (FDW-10819) is held to the rule of a store the host declares: no scripts, and maintenance for
    // the global tenant alone.
    private async Task<IGenericResult<(Guid? ConnectionId, IDataConnection Connection)>> AdmitStored(
        string description, string dataStore, bool onHostStores, CancellationToken cancellationToken)
    {
        var holds = await ConnectionOf(dataStore, cancellationToken).ConfigureAwait(false) is { } connectionId
            ? await _purposes.HoldsPlatformRows(connectionId, cancellationToken).ConfigureAwait(false)
            : GenericResult<bool>.Success(false);
        if (holds.IsFailure)
        {
            return holds.ToNewResult<(Guid?, IDataConnection)>();
        }

        if (!holds.Value)
        {
            return await Resolve(dataStore, _connections.Get, cancellationToken).ConfigureAwait(false);
        }

        if (!onHostStores)
        {
            return Refusal(EtlGatewayLog.PlatformStoreRefused(_logger, dataStore, description));
        }

        return HostStoreMaintenance.May(_authentication?.Current)
            ? await Resolve(dataStore, _platformConnections.Get, cancellationToken).ConfigureAwait(false)
            : Refusal(EtlGatewayLog.GlobalTenantRequired(_logger, description, HostStoreMaintenance.Refusal(dataStore)));
    }

    private async Task<IGenericResult> AdmitPurpose(string dataStore, CancellationToken cancellationToken)
        => await ConnectionOf(dataStore, cancellationToken).ConfigureAwait(false) is { } connectionId
            ? await _purposes.Admit(connectionId, cancellationToken).ConfigureAwait(false)
            : GenericResult.Success();

    // The connection a store states. A store that cannot be read or states none answers null and is left to Resolve, which refuses it with its own reason.
    private async Task<Guid?> ConnectionOf(string dataStore, CancellationToken cancellationToken)
    {
        var store = await _dataStores.Get(dataStore, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        return store.IsSuccess ? store.Value?.ConnectionId : null;
    }

    private static IGenericResult<(Guid? ConnectionId, IDataConnection Connection)> Refusal(IGenericMessage message) =>
        GenericResult<(Guid?, IDataConnection)>.Failure(message);

    private async Task<IGenericResult<T>> Run<T>(string description, string dataStore, Guid? connectionId, Func<Task<IGenericResult<T>>> execute)
    {
        EtlGatewayLog.Running(_logger, description, dataStore);
        var stopwatch = Stopwatch.StartNew();
        var result = await execute().ConfigureAwait(false);
        stopwatch.Stop();
        if (result.IsSuccess)
        {
            EtlGatewayLog.Completed(_logger, description, dataStore, stopwatch.Elapsed.TotalMilliseconds);
            return result;
        }

        // A failure the store's connection returned names that connection, so a run that stops on it can say which connection it came from (FDW-4334, as FDW-4279 does in the data gateways).
        // A connection the host declares has no id, so its failure is returned as it is.
        EtlGatewayLog.Failed(_logger, description, dataStore, result.CurrentMessage);
        return connectionId is { } raisedBy ? ConnectionFailures.RaisedBy<T>(result, raisedBy) : result;
    }

    // The store's connection when it takes such a command itself, else the script extension this host references for it when that takes
    // one. A host that references no extension for that kind of connection finds none, and the caller refuses.
    private static T? Capable<T>(IDataConnection connection)
        where T : class =>
        connection is T own ? own : ScriptedConnectionTypes.All().Select(type => type.Adapt(connection)).OfType<T>().FirstOrDefault();

    // The store's connection, as the given provider opens it.
    private async Task<IGenericResult<(Guid? ConnectionId, IDataConnection Connection)>> Resolve(
        string dataStore, Func<Guid, CancellationToken, Task<IGenericResult<IDataConnection>>> open, CancellationToken cancellationToken)
    {
        // The store's row alone: ConnectionId is a field of it, and reading it whole would compose everything under it.
        var store = await _dataStores.Get(dataStore, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (store.IsFailure || store.Value is null)
        {
            return GenericResult<(Guid?, IDataConnection)>.Failure(EtlGatewayLog.StoreNotResolved(_logger, dataStore, store.NoValueReason().Message));
        }

        // An abstract data store (FDW-8723) has no connection, so a command is refused on it before any connection is looked up.
        if (store.Value.ConnectionId is not { } connectionId || connectionId == Guid.Empty)
        {
            return GenericResult<(Guid?, IDataConnection)>.Failure(EtlGatewayLog.StoreNotResolved(_logger, dataStore, "it states no connection"));
        }

        var connection = await open(connectionId, cancellationToken).ConfigureAwait(false);
        if (connection.IsFailure || connection.Value is null)
        {
            // The connection provider refused or could not give this connection, so it raised the failure (FDW-4334).
            return ConnectionFailures.RaisedBy<(Guid?, IDataConnection)>(
                ConnectionFailures.Caused<(Guid?, IDataConnection)>(
                    connection, EtlGatewayLog.StoreNotResolved(_logger, dataStore, connection.NoValueReason().Message)),
                connectionId);
        }

        return GenericResult<(Guid?, IDataConnection)>.Success((connectionId, connection.Value));
    }

    // The connection of a store the host declares: the one the host declares under the store's name, as the data gateway reaches such a store.
    // No configuration row holds either, so there is no connection id to read or to report.
    private async Task<IGenericResult<(Guid? ConnectionId, IDataConnection Connection)>> ResolveDeclared(string dataStore, CancellationToken cancellationToken)
    {
        var connection = await _declaredConnections.Get(dataStore, cancellationToken).ConfigureAwait(false);
        return connection.IsFailure || connection.Value is null
            ? ConnectionFailures.Caused<(Guid?, IDataConnection)>(
                connection, EtlGatewayLog.StoreNotResolved(_logger, dataStore, connection.NoValueReason().Message))
            : GenericResult<(Guid?, IDataConnection)>.Success((null, connection.Value));
    }

    // Whether the host declared the store. A store that does not exist is not the host's (Resolve refuses it next); a lookup that broke
    // says nothing, so it is a failure and the command is refused, never read as "not the host's" (FDW-4281).
    private async Task<IGenericResult<bool>> HostDeclaration(string dataStore, CancellationToken cancellationToken)
    {
        var store = await _dataStoreProvider.GetReference(dataStore, cancellationToken).ConfigureAwait(false);
        if (store.IsFailure)
        {
            return FailureCategory.IsMissing(store)
                ? GenericResult<bool>.Success(false)
                : store.ToNewResult<bool>();
        }

        return store.Value is { } found
            ? GenericResult<bool>.Success(found.DeclaredByHost)
            : GenericResult<bool>.Failure(EtlGatewayLog.StoreNotResolved(_logger, dataStore, "the data store provider answered with no store"));
    }

    private bool HoldsTheRole() =>
        _authentication?.Current is { } caller && caller.Roles.Contains(ScriptRoles.DataEngineer, StringComparer.OrdinalIgnoreCase);
}

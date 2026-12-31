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
    private readonly ILogger<EtlGatewayService> _logger;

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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<T>> Execute<T>(IScriptedDataCommand<T> command, string dataStore, CancellationToken cancellationToken = default)
    {
        var description = $"{command.CommandType} script";
        var admitted = await Admit(description, command.FirstProblem(), dataStore, onHostStores: false, cancellationToken).ConfigureAwait(false);
        if (!admitted.HasSucceeded(out var store))
        {
            return admitted.PassUp<T>();
        }

        if (Capable<IScriptedDataConnection>(store.Connection) is not { } scripted)
        {
            return Failure.From(EtlGatewayLog<EtlGatewayService>.NotSupported(_logger, dataStore, description));
        }

        // A script is arbitrary text, so it runs only on a connection that keeps it inside its own database (FDW-10829).
        if (scripted is not ILimitsScripts limits)
        {
            return Failure.From(EtlGatewayLog<EtlGatewayService>.ScriptsNotLimited(_logger, dataStore, description));
        }

        var limited = limits.ScriptsAreLimited();
        return limited.IsSuccess
            ? await Run(description, dataStore, store.ConnectionId, token => scripted.Execute(command, token), cancellationToken).ConfigureAwait(false)
            : limited.PassUp<T>();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<MaintenanceOutcome>> Execute(IMaintenanceCommand command, string dataStore, CancellationToken cancellationToken = default)
    {
        var description = $"{command.CommandType} maintenance command";
        var admitted = await Admit(description, command.FirstProblem(), dataStore, onHostStores: true, cancellationToken).ConfigureAwait(false);
        if (!admitted.HasSucceeded(out var store))
        {
            return admitted.PassUp<MaintenanceOutcome>();
        }

        return Capable<IMaintainedDataConnection>(store.Connection) is { } capable
            ? await Run(description, dataStore, store.ConnectionId, token => capable.Execute(command, token), cancellationToken).ConfigureAwait(false)
            : Failure.From(EtlGatewayLog<EtlGatewayService>.MaintenanceNotSupported(_logger, dataStore, description));
    }

    // The checks every command passes before its store's connection is used. Scripts and maintenance commands differ in one: whether the
    // command runs on a store of the platform, declared by the host or stored.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<(Guid? ConnectionId, IDataConnection Connection)>> Admit(
        string description, IGenericMessage? problem, string dataStore, bool onHostStores, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(dataStore))
        {
            return Failure.From(EtlGatewayLog<EtlGatewayService>.CommandInvalid(_logger, string.Empty, description, "the data store's name is required"));
        }

        if (problem is not null)
        {
            return Failure.From(EtlGatewayLog<EtlGatewayService>.CommandInvalid(_logger, dataStore, description, problem.Message));
        }

        // Before the role: a connection granted for a purpose is refused to every role, and the answer says so (FDW-10801).
        var purpose = await AdmitPurpose(dataStore, cancellationToken).ConfigureAwait(false);
        if (!purpose.IsSuccess)
        {
            return purpose.PassUp<(Guid? ConnectionId, IDataConnection Connection)>();
        }

        // Why a role and not the system context: a script is arbitrary text and a maintenance command deletes rows and holds locks, so
        // each is run on behalf of a person or a run that holds the data engineer role, never on the platform's own authority.
        if (!HoldsTheRole())
        {
            return Failure.From(EtlGatewayLog<EtlGatewayService>.RoleRequired(_logger, dataStore, description, ScriptRoles.DataEngineer));
        }

        // Why a script is refused on a host store: the store holds the configuration, identity and operations the host runs on, and a script
        // is arbitrary text. A maintenance command runs there (FDW-10210), for the global tenant alone (FDW-10466).
        var declaration = await HostDeclaration(dataStore, cancellationToken).ConfigureAwait(false);
        if (declaration.IsCancelled)
        {
            return declaration.PassUp<(Guid? ConnectionId, IDataConnection Connection)>();
        }

        if (!declaration.HasSucceeded(out var isHostStore))
        {
            return declaration.Caused(EtlGatewayLog<EtlGatewayService>.StoreLookupFailed(_logger, dataStore, description, declaration.CurrentMessage))
                .PassUp<(Guid? ConnectionId, IDataConnection Connection)>();
        }

        if (!isHostStore)
        {
            return await AdmitStored(description, dataStore, onHostStores, cancellationToken).ConfigureAwait(false);
        }

        if (!onHostStores)
        {
            return Failure.From(EtlGatewayLog<EtlGatewayService>.HostStoreRefused(_logger, dataStore, description));
        }

        return HostStoreMaintenance.May(_authentication?.Current)
            ? await ResolveDeclared(dataStore, cancellationToken).ConfigureAwait(false)
            : Failure.From(EtlGatewayLog<EtlGatewayService>.GlobalTenantRequired(_logger, description, HostStoreMaintenance.Refusal(dataStore)));
    }

    // A stored data store the platform keeps its own rows in (FDW-10819) is held to the rule of a store the host declares: no scripts, and maintenance for
    // the global tenant alone.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<(Guid? ConnectionId, IDataConnection Connection)>> AdmitStored(
        string description, string dataStore, bool onHostStores, CancellationToken cancellationToken)
    {
        var stated = await ConnectionOf(dataStore, cancellationToken).ConfigureAwait(false);
        if (!stated.HasSucceeded(out var connectionId))
        {
            return stated.PassUp<(Guid? ConnectionId, IDataConnection Connection)>();
        }

        var holds = connectionId is { } id
            ? await _purposes.HoldsPlatformRows(id, cancellationToken).ConfigureAwait(false)
            : Result<bool>.Succeeded(false);
        if (!holds.HasSucceeded(out var holdsPlatformRows))
        {
            return holds.PassUp<(Guid? ConnectionId, IDataConnection Connection)>();
        }

        if (!holdsPlatformRows)
        {
            return await Resolve(dataStore, _connections.Get, cancellationToken).ConfigureAwait(false);
        }

        if (!onHostStores)
        {
            return Failure.From(EtlGatewayLog<EtlGatewayService>.PlatformStoreRefused(_logger, dataStore, description));
        }

        return HostStoreMaintenance.May(_authentication?.Current)
            ? await Resolve(dataStore, _platformConnections.Get, cancellationToken).ConfigureAwait(false)
            : Failure.From(EtlGatewayLog<EtlGatewayService>.GlobalTenantRequired(_logger, description, HostStoreMaintenance.Refusal(dataStore)));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> AdmitPurpose(string dataStore, CancellationToken cancellationToken)
    {
        var stated = await ConnectionOf(dataStore, cancellationToken).ConfigureAwait(false);
        if (!stated.HasSucceeded(out var connectionId))
        {
            return stated.PassUp();
        }

        return connectionId is { } id
            ? await _purposes.Admit(id, cancellationToken).ConfigureAwait(false)
            : Result.Succeeded();
    }

    // The connection a store states; no value for a store that does not exist or states none, which Resolve refuses next. A read that broke says nothing about
    // the connection, so it is a failure and the command is refused.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Guid?>> ConnectionOf(string dataStore, CancellationToken cancellationToken)
    {
        var store = await _dataStores.Get(dataStore, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (store.IsCancelled)
        {
            return store.PassUp<Guid?>();
        }

        if (!store.HasSucceeded(out var stated))
        {
            return FailureCategory.IsMissing(store)
                ? Result<Guid?>.NoValue()
                : store.Caused(EtlGatewayLog<EtlGatewayService>.StoreNotResolved(_logger, dataStore, ReasonForCaller(store))).PassUp<Guid?>();
        }

        return stated?.ConnectionId is { } connectionId ? Result<Guid?>.Succeeded(connectionId) : Result<Guid?>.NoValue();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<T>> Run<T>(string description, string dataStore, Guid? connectionId, Func<CancellationToken, Task<Result<T>>> execute, CancellationToken cancellationToken)
    {
        EtlGatewayLog<EtlGatewayService>.Running(_logger, description, dataStore);
        var stopwatch = Stopwatch.StartNew();
        var result = await execute(cancellationToken).ConfigureAwait(false);
        stopwatch.Stop();
        if (result.HasSucceeded(out _))
        {
            EtlGatewayLog<EtlGatewayService>.Completed(_logger, description, dataStore, stopwatch.Elapsed.TotalMilliseconds);
            return result;
        }

        // A failure the store's connection returned names that connection, so a run that stops on it can say which connection it came from (FDW-4334, as FDW-4279 does in the data gateways).
        // A connection the host declares has no id, so its failure is returned as it is.
        EtlGatewayLog<EtlGatewayService>.Failed(_logger, description, dataStore, result.CurrentMessage);
        return result.IsFailure && connectionId is { } raisedBy ? ConnectionFailures.RaisedBy<T>(result.PassUp(), raisedBy) : result;
    }

    // The store's connection when it takes such a command itself, else the script extension this host references for it when that takes
    // one. A host that references no extension for that kind of connection finds none, and the caller refuses.
    private static T? Capable<T>(IDataConnection connection)
        where T : class =>
        connection is T own ? own : ScriptedConnectionTypes.All().Select(type => type.Adapt(connection)).OfType<T>().FirstOrDefault();

    // What a caller is told of why: FDW's text for a caller, never the log line of a coded message.
    private static string ReasonForCaller<T>(Result<T> failed)
    {
        var reason = failed.NoValueReason();
        if (reason is IClientMessage { ClientText: { Length: > 0 } text })
            return text;

        return reason.Code is { Length: > 0 } ? FailureRecordText.Of(failed.PassUp()) : reason.Message;
    }

    // The store's connection, as the given provider opens it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<(Guid? ConnectionId, IDataConnection Connection)>> Resolve(
        string dataStore, Func<Guid, CancellationToken, Task<Result<IDataConnection>>> open, CancellationToken cancellationToken)
    {
        // The store's row alone: ConnectionId is a field of it, and reading it whole would compose everything under it.
        var store = await _dataStores.Get(dataStore, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (store.IsCancelled)
        {
            return store.PassUp<(Guid? ConnectionId, IDataConnection Connection)>();
        }

        if (!store.HasSucceeded(out var storeValue))
        {
            return store.Caused(EtlGatewayLog<EtlGatewayService>.StoreNotResolved(_logger, dataStore, ReasonForCaller(store))).PassUp<(Guid? ConnectionId, IDataConnection Connection)>();
        }

        if (storeValue is null)
        {
            return Failure.From(EtlGatewayLog<EtlGatewayService>.StoreNotResolved(_logger, dataStore, ReasonForCaller(store)));
        }

        // An abstract data store (FDW-8723) has no connection, so a command is refused on it before any connection is looked up.
        if (storeValue.ConnectionId is not { } connectionId || connectionId == Guid.Empty)
        {
            return Failure.From(EtlGatewayLog<EtlGatewayService>.StoreNotResolved(_logger, dataStore, "it states no connection"));
        }

        var connection = await open(connectionId, cancellationToken).ConfigureAwait(false);
        if (!connection.HasSucceeded(out var connectionValue) || connectionValue is null)
        {
            // The connection provider refused or could not give this connection, so it raised the failure (FDW-4334).
            return ConnectionFailures.RaisedBy<(Guid? ConnectionId, IDataConnection Connection)>(
                ConnectionFailures.Caused<(Guid? ConnectionId, IDataConnection Connection)>(
                    connection.WithoutValue(), EtlGatewayLog<EtlGatewayService>.StoreNotResolved(_logger, dataStore, ReasonForCaller(connection))).WithoutValue(),
                connectionId);
        }

        return Result<(Guid? ConnectionId, IDataConnection Connection)>.Succeeded((connectionId, connectionValue));
    }

    // The connection of a store the host declares: the one the host declares under the store's name, as the data gateway reaches such a store.
    // No configuration row holds either, so there is no connection id to read or to report.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<(Guid? ConnectionId, IDataConnection Connection)>> ResolveDeclared(string dataStore, CancellationToken cancellationToken)
    {
        var connection = await _declaredConnections.Get(dataStore, cancellationToken).ConfigureAwait(false);
        return !connection.HasSucceeded(out var connectionValue) || connectionValue is null
            ? ConnectionFailures.Caused<(Guid? ConnectionId, IDataConnection Connection)>(
                connection.WithoutValue(), EtlGatewayLog<EtlGatewayService>.StoreNotResolved(_logger, dataStore, ReasonForCaller(connection)))
            : Result<(Guid? ConnectionId, IDataConnection Connection)>.Succeeded((null, connectionValue));
    }

    // Whether the host declared the store. A store that does not exist is not the host's (Resolve refuses it next); a lookup that broke
    // says nothing, so it is a failure and the command is refused, never read as "not the host's" (FDW-4281).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> HostDeclaration(string dataStore, CancellationToken cancellationToken)
    {
        var store = await _dataStoreProvider.GetReference(dataStore, cancellationToken).ConfigureAwait(false);
        if (!store.HasSucceeded(out var storeValue))
        {
            return FailureCategory.IsMissing(store)
                ? Result<bool>.Succeeded(false)
                : store.PassUp<bool>();
        }

        return storeValue is { } found
            ? Result<bool>.Succeeded(found.DeclaredByHost)
            : Failure.From(EtlGatewayLog<EtlGatewayService>.StoreNotResolved(_logger, dataStore, "the data store provider answered with no store"));
    }

    private bool HoldsTheRole() =>
        _authentication?.Current is { } caller && caller.Roles.Contains(ScriptRoles.DataEngineer, StringComparer.OrdinalIgnoreCase);
}

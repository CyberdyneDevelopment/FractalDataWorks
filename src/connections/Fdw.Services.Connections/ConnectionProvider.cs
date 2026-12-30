using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Results.Abstractions;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Logging;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Connections.Abstractions.DocumentRecords;
using Fdw.Services.Results;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.Connections.Results;
using Fdw.ServiceTypes;

namespace Fdw.Services.Connections;

/// <summary>
/// Resolves connections by name or id, and exposes them as data connections.
/// </summary>
/// <remarks>
/// The domain configuration provider supplies the implementation configuration; the factory registered
/// for that Implementation builds the connection. Nothing is cached — the connection wraps a driver
/// that pools underneath, so a cache above it would add a disposal lifecycle and a staleness dance for
/// nothing.
/// </remarks>
public sealed class ConnectionProvider
    : DomainServiceProviderBase<
          IGenericConnection,
          IConnectionImplementationConfiguration,
          IServiceFactory<IGenericConnection>,
          IConnectionConfigurationProvider>,
      IConnectionProvider,
      IDataConnectionProvider,
      IDocumentConnectionProvider,
      IDocumentRecordConnectionProvider,
      IAdministeredConnectionProvider,
      IPlatformConnectionProvider
{

    private readonly ILogger<ConnectionProvider> _logger;
    private readonly IConnectionDisabledStates _disabledStates;
    private readonly IConnectionPurposeGate _purposes;

    /// <summary>Gets how this provider reads the configuration it builds a service from.</summary>
    /// <remarks>A live connection is built from the configuration (its type, its settings, its secrets) and shows no description, and nothing saves the configuration back (FDW-7351).</remarks>
    protected override ConfigurationReadOptions ReadOptions => ConfigurationReadOptions.WithoutFilledMembers;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConnectionProvider"/> class.
    /// </summary>
    /// <param name="disabledStates">Where a connection's disabled state is read from (FDW-3951).</param>
    /// <param name="purposes">Refuses a connection granted for a purpose (FDW-10801) or serving the platform's own rows (FDW-10819).</param>
    /// <param name="logger">The logger instance.</param>
    /// <param name="slotValues">What fills the slot placeholders a connection's declared fields state (FDW-8433); without it such a connection is refused.</param>
    public ConnectionProvider(
        IConnectionDisabledStates disabledStates,
        IConnectionPurposeGate purposes,
        ILogger<ConnectionProvider> logger,
        ISlotValues? slotValues = null)
        : base(logger ?? NullLogger<ConnectionProvider>.Instance)
    {
        _disabledStates = disabledStates;
        _purposes = purposes;
        _logger = logger ?? NullLogger<ConnectionProvider>.Instance;
        SlotValues = slotValues;
    }

    /// <inheritdoc />
    protected override ISlotValues? SlotValues { get; }

    /// <summary>
    /// Refuses a connection granted for a purpose (FDW-10801) and one that serves the platform's own rows (FDW-10819), then what <see cref="AdmitForItsPurpose"/> refuses.
    /// </summary>
    /// <param name="configuration">The connection's configuration.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or the refusal; the failure of the read when the grants could not be read.</returns>
    /// <remarks>
    /// Every way to a connection comes here except the faces that serve a purpose (<see cref="IDocumentConnectionProvider"/>,
    /// <see cref="IDocumentRecordConnectionProvider"/>), <see cref="IAdministeredConnectionProvider"/> and <see cref="IPlatformConnectionProvider"/>.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result> Admit(
        IConnectionImplementationConfiguration configuration, CancellationToken cancellationToken = default)
    {
        var admitted = await _purposes.Admit(configuration.Name, cancellationToken).ConfigureAwait(false);
        if (!admitted.IsSuccess)
        {
            return admitted;
        }

        var own = await _purposes.AdmitOwnData(configuration.Id, null, cancellationToken).ConfigureAwait(false);
        return own.IsSuccess
            ? await AdmitForItsPurpose(configuration, cancellationToken).ConfigureAwait(false)
            : own;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<IGenericConnection>> Get(string name, CancellationToken cancellationToken = default)
        => Limited(await base.Get(name, cancellationToken).ConfigureAwait(false));

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<IGenericConnection>> Get(Guid id, CancellationToken cancellationToken = default)
        => Limited(await base.Get(id, cancellationToken).ConfigureAwait(false));

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<IGenericConnection>> Get(IGenericConfiguration configuration, CancellationToken cancellationToken = default)
        => Limited(await base.Get(configuration, cancellationToken).ConfigureAwait(false));

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<IReadOnlyList<IGenericConnection>>> Get(CancellationToken cancellationToken = default)
    {
        var connections = await base.Get(cancellationToken).ConfigureAwait(false);
        foreach (var connection in connections.HasSucceeded(out var all) && all is not null ? all : [])
        {
            Limit(connection);
        }

        return connections;
    }

    // A connection for general use keeps its sessions in its own database (FDW-10829). The faces for a purpose, an administrator and the platform do not pass here.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<IGenericConnection> Limited(Result<IGenericConnection> opened)
    {
        if (opened.HasSucceeded(out var connection) && connection is not null)
        {
            Limit(connection);
        }

        return opened;
    }

    private void Limit(IGenericConnection connection) => (connection as ISessionLimitedConnection)?.KeepSessionsInOwnDatabase(_purposes.PlatformConnections);

    // What the platform's own services are refused: a connection granted for a purpose, and what AdmitForItsPurpose refuses.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> AdmitForThePlatform(IConnectionImplementationConfiguration configuration, CancellationToken cancellationToken)
    {
        var admitted = await _purposes.Admit(configuration.Name, cancellationToken).ConfigureAwait(false);
        return admitted.IsSuccess
            ? await AdmitForItsPurpose(configuration, cancellationToken).ConfigureAwait(false)
            : admitted;
    }

    /// <summary>
    /// Refuses a disabled connection before any factory is chosen and before anything the factory would fetch (FDW-3951).
    /// </summary>
    /// <param name="configuration">The connection's configuration; its Id is the Id of the connection's domain row.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// Success for a connection that is not disabled, the coded failure ConnectionDisabled for one that is, and the failure
    /// of the read when the state could not be read: a connection whose state is unknown is not handed out.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> AdmitForItsPurpose(
        IConnectionImplementationConfiguration configuration, CancellationToken cancellationToken)
    {
        var state = await _disabledStates.Read(configuration.Id, cancellationToken).ConfigureAwait(false);
        if (!state.HasSucceeded(out var stateValue))
        {
            return state.PassUp();
        }

        if (stateValue is not { } disabled)
        {
            return AttestedReference(configuration);
        }

        return Failure.From(
            ConnectionsResultCodes.ByName("ConnectionDisabled"),
            _logger,
            ResultDetails.Create()
                .With("name", configuration.Name)
                .With("id", configuration.Id)
                .With("disabledAt", disabled.DisabledAt.ToString("O", CultureInfo.InvariantCulture))
                .With("reason", disabled.Reason));
    }

    // A reference to a secret the platform did not mint (a manager and key a person named) is read when the connection is opened only when a platform
    // administrator stated it (FDW-9302). Here, where every stored connection passes before a factory is chosen or a secret is fetched, so no provider
    // reads an unattested reference; a row carries no record of who wrote it, so an unstamped reference is refused, never stamped on the way past. A
    // connection that reads no secret, or whose secrets the platform minted, names nothing to attest.
    [ReturnsResultCodes(120001)]
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 69999)]
    [ReturnsResultCodeRange(90000, 100000)]
    private Result AttestedReference(IConnectionImplementationConfiguration configuration)
    {
        var connectionType = ConnectionTypes.ByName(configuration.Implementation);
        if (ReferenceEquals(connectionType, ConnectionTypes.NotFound))
        {
            // No type is registered for the implementation, so no factory can be chosen and the build refuses it by name.
            return Result.Succeeded();
        }

        var slots = connectionType.CredentialSlots(configuration, _logger);
        if (!slots.HasSucceeded(out var slotsValue))
        {
            return slots.PassUp();
        }

        if (ConnectionCredentialSecretName.IsExternal(slotsValue!))
        {
            var attested = SecretReferenceReservation.RefuseAtUse(configuration.Name, configuration.SecretReferenceStatedBy, _logger);
            if (!attested.IsSuccess)
            {
                return attested;
            }
        }

        return connectionType.RequireCredentials(configuration, _logger);
    }

    // IDataConnectionProvider — every Get, cast to IDataConnection

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<IDataConnection>> IDataConnectionProvider.Get(string name, CancellationToken cancellationToken)
        => Cast<IDataConnection>(await Get(name, cancellationToken).ConfigureAwait(false), _logger);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<IDataConnection>> IDataConnectionProvider.Get(IGenericConfiguration configuration, CancellationToken cancellationToken)
        => Cast<IDataConnection>(await Get(configuration, cancellationToken).ConfigureAwait(false), _logger);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<IDataConnection>> IDataConnectionProvider.Get(Guid id, CancellationToken cancellationToken)
        => Cast<IDataConnection>(await Get(id, cancellationToken).ConfigureAwait(false), _logger);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<IReadOnlyList<IDataConnection>>> IDataConnectionProvider.Get(CancellationToken cancellationToken)
    {
        var result = await Get(cancellationToken).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue) || resultValue is null) return result.PassUp<IReadOnlyList<IDataConnection>>();
        return Result<IReadOnlyList<IDataConnection>>.Succeeded(resultValue.OfType<IDataConnection>().ToList());
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<T>> IDataConnectionProvider.Get<T>(string name, CancellationToken cancellationToken)
        => Cast<T>(await Get(name, cancellationToken).ConfigureAwait(false), _logger);

    // IDocumentConnectionProvider: every Get, cast to IDocumentConnection (FDW-1496)

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<IDocumentConnection>> IDocumentConnectionProvider.Get(string name, CancellationToken cancellationToken)
        => Cast<IDocumentConnection>(await Resolve(name, AdmitForItsPurpose, cancellationToken).ConfigureAwait(false), _logger);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<IDocumentConnection>> IDocumentConnectionProvider.Get(Guid id, CancellationToken cancellationToken)
        => Cast<IDocumentConnection>(await Resolve(id, AdmitForItsPurpose, cancellationToken).ConfigureAwait(false), _logger);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<IReadOnlyList<IDocumentConnection>>> IDocumentConnectionProvider.Get(CancellationToken cancellationToken)
    {
        var result = await ResolveAll(AdmitForItsPurpose, cancellationToken).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue) || resultValue is null) return result.PassUp<IReadOnlyList<IDocumentConnection>>();
        return Result<IReadOnlyList<IDocumentConnection>>.Succeeded(resultValue.OfType<IDocumentConnection>().ToList());
    }

    // IAdministeredConnectionProvider: a connection to test, check or grant, whatever it is granted for (FDW-10801)

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<IGenericConnection>> IAdministeredConnectionProvider.Get(string name, CancellationToken cancellationToken)
        => Resolve(name, AdmitForItsPurpose, cancellationToken);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<IGenericConnection>> IAdministeredConnectionProvider.Get(Guid id, CancellationToken cancellationToken)
        => Resolve(id, AdmitForItsPurpose, cancellationToken);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Task<Result<IGenericConnection>> IAdministeredConnectionProvider.Get(IGenericConfiguration configuration, CancellationToken cancellationToken)
        => Resolve(configuration, AdmitForItsPurpose, cancellationToken);

    // IPlatformConnectionProvider: a connection for one of the platform's own services, also the one its own rows are on (FDW-10819)

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<IDataConnection>> IPlatformConnectionProvider.Get(string name, CancellationToken cancellationToken)
        => Cast<IDataConnection>(await Resolve(name, AdmitForThePlatform, cancellationToken).ConfigureAwait(false), _logger);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<IDataConnection>> IPlatformConnectionProvider.Get(Guid id, CancellationToken cancellationToken)
        => Cast<IDataConnection>(await Resolve(id, AdmitForThePlatform, cancellationToken).ConfigureAwait(false), _logger);

    // IDocumentRecordConnectionProvider: every Get, answered as a DocumentRecord connection, itself or through its kind's extension (FDW-3673)

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<IDocumentRecordConnection>> IDocumentRecordConnectionProvider.Get(string name, CancellationToken cancellationToken)
        => AsDocumentRecordConnection(await Resolve(name, AdmitForItsPurpose, cancellationToken).ConfigureAwait(false));

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    async Task<Result<IDocumentRecordConnection>> IDocumentRecordConnectionProvider.Get(Guid id, CancellationToken cancellationToken)
        => AsDocumentRecordConnection(await Resolve(id, AdmitForItsPurpose, cancellationToken).ConfigureAwait(false));

    [ReturnsResultCodes(90002, 91010)]
    [ReturnsCodesOfArgument(nameof(result))]
    private Result<IDocumentRecordConnection> AsDocumentRecordConnection(Result<IGenericConnection> result)
    {
        if (!result.HasSucceeded(out var resultValue) || resultValue is not { } connection)
        {
            return result.PassUp<IDocumentRecordConnection>();
        }

        return DocumentRecordConnections.Of(connection) is { } records
            ? Result<IDocumentRecordConnection>.Succeeded(records)
            : Failure.From(
                ServicesResultCodes.ByName("ServiceCastFailed"),
                _logger,
                ResultDetails.Create("ExpectedType", nameof(IDocumentRecordConnection), "ActualType", connection.GetType().Name));
    }
}

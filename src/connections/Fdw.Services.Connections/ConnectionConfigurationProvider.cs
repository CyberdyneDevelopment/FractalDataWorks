using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Connections.Logging;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections;

/// <summary>Supplies the Connection configuration.</summary>
/// <remarks>
/// A connection's <c>Description</c> is not a column of <c>conn.Connection</c> (FDW-6208): it is a row of the descriptions table under the description type <c>Connection</c>,
/// written in the unit of the connection's save, read with every connection this provider composes with its filled members, and removed with the connection. The member is on
/// <see cref="IConnectionImplementationConfiguration"/>, so this one provider serves every connection type. A list search finds a connection by its name and its description
/// (FDW-8146), and by its environment, which is a field of the domain row (<see cref="ConnectionDomainConfiguration"/>, FDW-8168).
/// </remarks>
public sealed class ConnectionConfigurationProvider
    : DomainConfigurationProviderBase<IConnectionImplementationConfiguration, ConnectionDomainConfiguration>,
      IConnectionConfigurationProvider,
      IConfigurationWriteObserver<IConnectionImplementationConfiguration>,
      IConfigurationRenameGate,
      IConfigurationNameGate<IConnectionImplementationConfiguration>,
      IConfigurationOwnText<IConnectionImplementationConfiguration>,
      IReferencedConfigurationProvider<IConnectionImplementationConfiguration>,
      IAppLinkedConfigurationProvider<IConnectionImplementationConfiguration>,
      IPlacedConfigurationProvider<IConnectionImplementationConfiguration>,
      IStatedPlacementConfigurationProvider<IConnectionImplementationConfiguration>,
      IOrganizationOwnedConfigurationProvider<IConnectionImplementationConfiguration>
{
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly IDescriptionWriter _writer;
    private readonly IDescriptionQueries _queries;
    private readonly Lazy<IConfigurationPlacement> _placement;
    private readonly Lazy<IConnectionPurposeGate> _purposes;
    private readonly ILogger<ConnectionConfigurationProvider> _logger;

    /// <summary>Initializes a new instance of the <see cref="ConnectionConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="placement">The workspace links of the connections, asked for at the first use: a host reads connections before it can build it.</param>
    /// <param name="writer">Writes each connection's description in the unit of the connection's save (FDW-6208).</param>
    /// <param name="queries">Lets a list search the descriptions of the connections and read each one's own with its row (FDW-8146).</param>
    /// <param name="appLinks">Which apps each connection is in; a deleted one is taken out of them in the unit that deletes it (FDW-10000).</param>
    /// <param name="purposes">Refuses the rename of a connection that serves a purpose (FDW-10801) and a name a grant holds (FDW-11041), asked for at the first of either.</param>
    public ConnectionConfigurationProvider(
        ILogger<ConnectionConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName,
        Lazy<IConfigurationPlacement> placement,
        IDescriptionWriter writer,
        IDescriptionQueries queries,
        IConfigurationAppLinks appLinks,
        Lazy<IConnectionPurposeGate> purposes)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
        _placement = placement;
        _writer = writer;
        _queries = queries;
        AppLinks = appLinks;
        _purposes = purposes;
        _logger = logger ?? NullLogger<ConnectionConfigurationProvider>.Instance;
    }

    /// <inheritdoc />
    public IConfigurationPlacement Placement => _placement.Value;

    /// <inheritdoc />
    public string PlacementKind => ConnectionItemType.KindName;

    /// <inheritdoc />
    /// <remarks>A connection is put in a workspace only when its write states one.</remarks>
    public bool Needs(IConnectionImplementationConfiguration record) => false;

    /// <inheritdoc />
    public string StatedPlacementKind(IConnectionImplementationConfiguration record) => PlacementKind;

    /// <inheritdoc />
    public bool TakesStatedPlace(IConnectionImplementationConfiguration record) => true;

    /// <inheritdoc />
    public string AppLinkKind => "Connection";

    /// <inheritdoc />
    public IConfigurationAppLinks AppLinks { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> SearchedFields { get; } = [nameof(ConnectionDomainConfiguration.Name), nameof(ConnectionDomainConfiguration.Environment)];

    /// <inheritdoc />
    public string DescriptionType => ConnectionDescriptionType.OptionName;

    /// <inheritdoc />
    public IReadOnlyList<string> ContainedDescriptionTypes { get; } = [];

    /// <inheritdoc />
    public IDescriptionQueries Descriptions => _queries;

    /// <inheritdoc />
    public void SetOwnText(IConnectionImplementationConfiguration record, string text) => record.Description = text;

    /// <inheritdoc />
    /// <remarks>A connection saved with no text removes the one it had; nothing invents one.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Written(IConnectionImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.Describe(DescriptionType, DescriptionSubType, record.Id, record.Name, record.Description, unit, cancellationToken);

    /// <inheritdoc />
    /// <remarks>A connection's descriptions name it, so they go with it, in every language, before it is retired.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.DeleteAbout(DescriptionType, memberId, unit, cancellationToken);

    /// <inheritdoc />
    /// <remarks>A grant holds the connection's name, so a connection that serves a purpose keeps it.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> AdmitsRename(Guid id, string storedName, string newName, CancellationToken cancellationToken = default)
        => _purposes.Value.AdmitRename(storedName, newName, cancellationToken);

    /// <inheritdoc />
    /// <remarks>A grant holds a name and no Id, so no connection takes a name a current grant holds.</remarks>
    // FDW-11019: the connection that comes back under its old Id (record.Id) is the one to admit here.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> AdmitsName(
        IConnectionImplementationConfiguration record, string name, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _purposes.Value is IConnectionNameGate names
            ? names.AdmitName(name, cancellationToken)
            : Task.FromResult<Result>(Failure.From(ConnectionPurposeLog<ConnectionConfigurationProvider>.NamesNotChecked(_logger, name, _purposes.Value.GetType().Name)));

    /// <inheritdoc/>
    public bool GiveTo(IConnectionImplementationConfiguration record, Guid organizationId)
    {
        if (record.OrganizationId is null)
            record.OrganizationId = organizationId;

        return record.OrganizationId == organizationId;
    }
}

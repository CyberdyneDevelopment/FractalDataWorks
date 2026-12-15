using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging;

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
      IConfigurationOwnText<IConnectionImplementationConfiguration>,
      IReferencedConfigurationProvider<IConnectionImplementationConfiguration>
{
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly IDescriptionWriter _writer;
    private readonly IDescriptionQueries _queries;

    /// <summary>Initializes a new instance of the <see cref="ConnectionConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="writer">Writes each connection's description in the unit of the connection's save (FDW-6208).</param>
    /// <param name="queries">Lets a list search the descriptions of the connections and read each one's own with its row (FDW-8146).</param>
    public ConnectionConfigurationProvider(
        ILogger<ConnectionConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName,
        IDescriptionWriter writer,
        IDescriptionQueries queries)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
        _writer = writer;
        _queries = queries;
    }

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
    public Task<IGenericResult> Written(IConnectionImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.Describe(DescriptionType, DescriptionSubType, record.Id, record.Name, record.Description, unit, cancellationToken);

    /// <inheritdoc />
    /// <remarks>A connection's descriptions name it, so they go with it, in every language, before it is retired.</remarks>
    public Task<IGenericResult> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.DeleteAbout(DescriptionType, memberId, unit, cancellationToken);
}

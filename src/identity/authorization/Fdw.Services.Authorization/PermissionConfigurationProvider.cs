using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authorization.Commands;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authorization;

/// <summary>Supplies the Permission configuration.</summary>
/// <remarks>
/// A permission's <c>Description</c> is not a column of <c>authz.Permission</c> (FDW-6208): it is a row of the descriptions table under the description type <c>Permission</c>, written in the
/// unit of the permission's save, filled once for every set of composed permissions, joined to its row in every page of domain records this provider reads (FDW-8145), and removed with
/// the permission. A list search finds a permission by its name, its display name and its description.
/// </remarks>
[NotLimitedToTenant("The server has one set of these for all tenants.")]
public sealed class PermissionConfigurationProvider
    : DomainConfigurationProviderBase<IPermissionImplementationConfiguration, PermissionDomainConfiguration>,
      IPermissionConfigurationProvider,
      IConfigurationWriteObserver<IPermissionImplementationConfiguration>,
      IConfigurationReadObserver<IPermissionImplementationConfiguration>,
      IConfigurationOwnText<PermissionDomainConfiguration>,
      IReferencedConfigurationProvider<IPermissionImplementationConfiguration>
{
    private const string OwnType = PermissionDescriptionType.OptionName;
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly IDescriptionWriter _writer;
    private readonly IDescriptionReader _reader;
    private readonly IDescriptionQueries _queries;

    /// <summary>Initializes a new instance of the <see cref="PermissionConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="writer">Writes each permission's description in the unit of the permission's save (FDW-6208).</param>
    /// <param name="reader">Reads the descriptions of the permissions a read has just composed, once for the set (FDW-6208).</param>
    /// <param name="queries">The query parts a list search over the permissions' descriptions and the list's joined read of them are made of (FDW-8145).</param>
    public PermissionConfigurationProvider(
        ILogger<PermissionConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName,
        IDescriptionWriter writer,
        IDescriptionReader reader,
        IDescriptionQueries queries)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
        _writer = writer;
        _reader = reader;
        _queries = queries;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> SearchedFields { get; } = [nameof(PermissionDomainConfiguration.Name), nameof(PermissionDomainConfiguration.DisplayName)];

    /// <inheritdoc />
    public string DescriptionType => OwnType;

    /// <inheritdoc />
    public IReadOnlyList<string> ContainedDescriptionTypes { get; } = [];

    /// <inheritdoc />
    public IDescriptionQueries Descriptions => _queries;

    /// <inheritdoc />
    public void SetOwnText(PermissionDomainConfiguration record, string text) => record.Description = text;

    /// <inheritdoc />
    /// <remarks>A permission saved with no text removes the one it had; nothing invents one.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Written(IPermissionImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.Describe(OwnType, DescriptionSubType, record.Id, record.Name, record.Description, unit, cancellationToken);

    /// <inheritdoc />
    /// <remarks>A permission with no description row keeps an empty description; no other language's text and no column stands in for it.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Read(IReadOnlyList<IPermissionImplementationConfiguration> records, DateTimeOffset? asOf, CancellationToken cancellationToken = default)
        => _reader.Fill(OwnType, DescriptionSubType, records, p => p.Id, (p, text) => p.Description = text, cancellationToken);

    /// <inheritdoc />
    /// <remarks>A permission's descriptions name it, so they go with it, in every language, before it is retired.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.DeleteAbout(OwnType, memberId, unit, cancellationToken);
}

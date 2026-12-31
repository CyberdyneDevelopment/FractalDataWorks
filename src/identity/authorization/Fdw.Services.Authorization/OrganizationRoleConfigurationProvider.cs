using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authorization;

/// <summary>Supplies the OrganizationRole configuration (FDW-1593).</summary>
/// <remarks>
/// An organization role's <c>Description</c> is not a column of <c>tenant.OrganizationRoleConfiguration</c> (FDW-6208): it is a row of the descriptions table under the description type
/// <c>OrganizationRole</c>, written in the unit of the role's save, filled once for every set of composed organization roles this provider reads, and removed with the role.
/// </remarks>
public sealed class OrganizationRoleConfigurationProvider
    : DomainConfigurationProviderBase<IOrganizationRoleImplementationConfiguration>,
      IOrganizationRoleConfigurationProvider,
      IConfigurationWriteObserver<IOrganizationRoleImplementationConfiguration>,
      IConfigurationOwnText<IOrganizationRoleImplementationConfiguration>,
      IReferencedConfigurationProvider<IOrganizationRoleImplementationConfiguration>,
      IConfigurationTableCarriesTenant
{
    private const string OwnType = OrganizationRoleDescriptionType.OptionName;
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly IDescriptionWriter _writer;
    private readonly IDescriptionQueries _queries;

    /// <summary>Initializes a new instance of the <see cref="OrganizationRoleConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="writer">Writes each organization role's description in the unit of the role's save (FDW-6208).</param>
    /// <param name="queries">Supplies the parts of the one query that searches the list of organization roles and reads each one's own description with its row (FDW-8147).</param>
    public OrganizationRoleConfigurationProvider(
        ILogger<OrganizationRoleConfigurationProvider> logger,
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
    /// <remarks>A organization role saved with no text removes the one it had; nothing invents one.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Written(IOrganizationRoleImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.Describe(OwnType, DescriptionSubType, record.Id, record.Name, record.Description, unit, cancellationToken);

    /// <inheritdoc />
    public IReadOnlyList<string> SearchedFields { get; } = [nameof(DomainConfiguration.Name)];

    /// <inheritdoc />
    public string DescriptionType => OwnType;

    /// <inheritdoc />
    public IReadOnlyList<string> ContainedDescriptionTypes { get; } = [];

    /// <inheritdoc />
    public IDescriptionQueries Descriptions => _queries;

    /// <inheritdoc />
    /// <remarks>A organization role with no description row keeps an empty description; no other language's text and no column stands in for it.</remarks>
    public void SetOwnText(IOrganizationRoleImplementationConfiguration record, string text) => record.Description = text;

    /// <inheritdoc />
    /// <remarks>An organization role's descriptions name it, so they go with it, in every language, before it is retired.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.DeleteAbout(OwnType, memberId, unit, cancellationToken);
}

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Identity.Abstractions;
using Fdw.Services.Identity.Commands;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Identity;

/// <summary>Supplies the Identity configuration.</summary>
/// <remarks>
/// An identity's <c>Description</c> is not a column of any <c>sec</c> identity table (FDW-6208): it is a row of the descriptions table under the description type <c>Identity</c>,
/// keyed by the identity's Id whichever mechanism its typed body belongs to. Only a body that implements <see cref="IDescribedConfiguration"/> carries a text; a body of a kind that
/// keeps none is saved without touching what is stored. This domain never fills a record on load (the descriptions domain reads the settings and the caller's
/// authentication, which would make a fill loop back into it), so a record that was read carries no text. The save is the only side this provider takes: a text is written in the
/// unit of the save, a save that states none keeps the stored text, and a stated blank removes it.
/// <para>
/// A list search finds an identity by its name and its description (FDW-8145). The search is a condition of the list's one query: no text is read, and the
/// descriptions service is asked only when a request states a search.
/// </para>
/// </remarks>
public sealed class IdentityServiceConfigurationProvider
    : DomainConfigurationProviderBase<IIdentityServiceImplementationConfiguration>,
      IIdentityServiceConfigurationProvider,
      IConfigurationWriteObserver<IIdentityServiceImplementationConfiguration>,
      IConfigurationListSearch,
      IReferencedConfigurationProvider<IIdentityServiceImplementationConfiguration>,
      IConfigurationTableCarriesTenant
{
    private const string OwnType = IdentityDescriptionType.OptionName;
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly IDescriptionWriter _writer;
    private readonly IDescriptionQueries _queries;

    /// <summary>Initializes a new instance of the <see cref="IdentityServiceConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="writer">Writes each identity's description in the unit of the identity's save (FDW-6208).</param>
    /// <param name="queries">The query parts a list search over the identities' descriptions is made of (FDW-8145).</param>
    public IdentityServiceConfigurationProvider(
        ILogger<IdentityServiceConfigurationProvider> logger,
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
    public IReadOnlyList<string> SearchedFields { get; } = [nameof(DomainConfiguration.Name)];

    /// <inheritdoc />
    public string DescriptionType => OwnType;

    /// <inheritdoc />
    public IReadOnlyList<string> ContainedDescriptionTypes { get; } = [];

    /// <inheritdoc />
    public IDescriptionQueries Descriptions => _queries;

    /// <inheritdoc />
    /// <remarks>A body with no description member, or a save with no text (null), keeps the text stored; a text is written; an empty or blank text removes it. Nothing invents one.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Written(IIdentityServiceImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => record is IDescribedConfiguration described
            ? _writer.DescribeWhenStated(OwnType, DescriptionSubType, record.Id, record.Name, described.Description, unit, cancellationToken)
            : Task.FromResult(Result.Succeeded());

    /// <inheritdoc />
    /// <remarks>An identity's descriptions name it, so they go with it, in every language, before it is retired.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.DeleteAbout(OwnType, memberId, unit, cancellationToken);
}

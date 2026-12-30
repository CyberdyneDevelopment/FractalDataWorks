using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authentication.Flow;

/// <summary>Supplies the AuthenticationFlow domain configuration.</summary>
/// <remarks>
/// A flow's <c>Description</c> is not a column of <c>auth.AuthenticationFlowConfiguration</c> (FDW-6208): it is a row of the descriptions table under the description type
/// <c>AuthenticationFlow</c>, written in the unit of the flow's save and removed with the flow. The flow is read at sign-in, with no caller to state a description language,
/// so this provider never fills the text on load: the flow administration, which shows it, reads it once for its answer. A flow loaded here carries a null text, and saving
/// it again (a gate or an on/off switch changed) keeps the stored one.
/// </remarks>
[NotLimitedToTenant("The server has one set of these for all tenants.")]
public sealed class AuthenticationFlowConfigurationProvider
    : DomainConfigurationProviderBase<IAuthenticationFlowImplementationConfiguration>,
      IAuthenticationFlowConfigurationProvider,
      IConfigurationListSearch,
      IConfigurationWriteObserver<IAuthenticationFlowImplementationConfiguration>,
      IReferencedConfigurationProvider<IAuthenticationFlowImplementationConfiguration>
{
    private const string OwnType = AuthenticationFlowDescriptionType.OptionName;
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly IDescriptionWriter _writer;
    private readonly IDescriptionQueries _queries;

    /// <summary>Initializes a new instance of the <see cref="AuthenticationFlowConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="writer">Writes each flow's description in the unit of the flow's save (FDW-6208).</param>
    /// <param name="queries">Supplies the condition that searches the list of authentication flows by their descriptions (FDW-8147); no read of this provider reads a text.</param>
    public AuthenticationFlowConfigurationProvider(
        ILogger<AuthenticationFlowConfigurationProvider> logger,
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
    /// <remarks>A authentication flow's own text is not read with its row: it is read where it is read today, and only the search reaches it here.</remarks>
    public string DescriptionType => OwnType;

    /// <inheritdoc />
    public IReadOnlyList<string> ContainedDescriptionTypes { get; } = [];

    /// <inheritdoc />
    public IDescriptionQueries Descriptions => _queries;

    /// <inheritdoc />
    /// <remarks>A save that states no text keeps the stored one; a stated blank removes it.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Written(IAuthenticationFlowImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.DescribeWhenStated(OwnType, DescriptionSubType, record.Id, record.Name, record.Description, unit, cancellationToken);

    /// <inheritdoc />
    /// <remarks>A flow's descriptions name it, so they go with it, in every language, before it is retired.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.DeleteAbout(OwnType, memberId, unit, cancellationToken);
}

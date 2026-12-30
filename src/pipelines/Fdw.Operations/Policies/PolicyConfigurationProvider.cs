using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Policies;

/// <summary>
/// The policy domain (FDW-9493): <c>workflow.Policy</c>. Each policy type's option registers the provider of its own table under its name. A policy's description is kept in the
/// descriptions table under the type <c>Policy</c>, written in the unit of the policy's write and filled on every read. A list search finds a policy by its name and its
/// description, as the other domain lists do (FDW-8146). An Alert policy is saved only with channels that its tenant has or the platform shares.
/// </summary>
public sealed class PolicyConfigurationProvider
    : DomainConfigurationProviderBase<IPolicyImplementationConfiguration>,
      IPolicyConfigurationProvider,
      IConfigurationWriteObserver<IPolicyImplementationConfiguration>,
      IConfigurationReadObserver<IPolicyImplementationConfiguration>,
      IReferencedConfigurationProvider<IPolicyImplementationConfiguration>,
      IConfigurationListSearch,
      IConfigurationTableCarriesTenant
{
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly IDescriptionWriter _writer;
    private readonly IDescriptionReader _reader;
    private readonly IDescriptionQueries _queries;
    private readonly DataStoreTarget _target;
    private readonly ILogger<PolicyConfigurationProvider> _logger;

    /// <summary>Initializes a new instance of the <see cref="PolicyConfigurationProvider"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="gatewayProvider">The configuration gateways.</param>
    /// <param name="dataStoreName">The data store the domain table is in.</param>
    /// <param name="pathName">The path (schema) of the domain table.</param>
    /// <param name="containerName">The domain table.</param>
    /// <param name="writer">Writes each policy's description.</param>
    /// <param name="reader">Reads each policy's description.</param>
    /// <param name="queries">The query parts a list search over the policies' descriptions is made of.</param>
    public PolicyConfigurationProvider(
        ILogger<PolicyConfigurationProvider> logger,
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
        _target = new DataStoreTarget(dataStoreName, pathName, containerName);
        _logger = logger ?? NullLogger<PolicyConfigurationProvider>.Instance;
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> SearchedFields { get; } = [nameof(DomainConfiguration.Name)];

    /// <inheritdoc/>
    public string DescriptionType => PolicyDescriptionType.OptionName;

    /// <inheritdoc/>
    public IReadOnlyList<string> ContainedDescriptionTypes { get; } = [];

    /// <inheritdoc/>
    public IDescriptionQueries Descriptions => _queries;

    /// <inheritdoc/>
    /// <remarks>An Alert policy with a level whose channel the policy's tenant cannot use is refused, and the unit rolls back.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Written(IPolicyImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        if (record is IAlertPolicyConfiguration alert)
        {
            var usable = await NotificationChannelChoice.Check(
                unit, _target, record.Id, [.. alert.Levels.Select(level => level.NotificationChannel)], _logger, cancellationToken).ConfigureAwait(false);
            if (!usable.IsSuccess)
            {
                return usable;
            }
        }

        return await _writer.Describe(DescriptionType, DescriptionSubType, record.Id, record.Name, record.Description, unit, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Read(IReadOnlyList<IPolicyImplementationConfiguration> records, DateTimeOffset? asOf, CancellationToken cancellationToken = default)
        => _reader.Fill(DescriptionType, DescriptionSubType, records, member => member.Id, (member, text) => member.Description = text, cancellationToken);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.DeleteAbout(DescriptionType, memberId, unit, cancellationToken);
}

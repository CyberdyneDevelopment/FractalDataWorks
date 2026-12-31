using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Notifications.Configuration;

/// <summary>Supplies the configured NotificationRule members.</summary>
/// <remarks>
/// A rule's <c>Description</c> is not a column of <c>notify.NotificationRule</c> (FDW-7203, a group of FDW-6208): it is a row of the descriptions table under the
/// description type <c>NotificationRule</c>, written in the unit of the rule's save, filled once for every set of composed rules, joined to its row in every page of
/// domain records this provider reads (FDW-8145), and removed with the rule. A list search finds a rule by its name and its description.
/// A rule is saved only with a channel that its tenant has or the platform shares.
/// </remarks>
public sealed class NotificationRuleConfigurationProvider
    : DomainConfigurationProviderBase<INotificationRuleImplementationConfiguration, NotificationRuleDomainConfiguration>,
      INotificationRuleConfigurationProvider,
      IConfigurationWriteObserver<INotificationRuleImplementationConfiguration>,
      IConfigurationReadObserver<INotificationRuleImplementationConfiguration>,
      IConfigurationOwnText<NotificationRuleDomainConfiguration>,
      IReferencedConfigurationProvider<INotificationRuleImplementationConfiguration>,
      IConfigurationTableCarriesTenant
{
    private const string OwnType = NotificationRuleDescriptionType.OptionName;
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly IDescriptionWriter _writer;
    private readonly IDescriptionReader _reader;
    private readonly IDescriptionQueries _queries;
    private readonly DataStoreTarget _target;
    private readonly ConfigurationRowReader _rows;
    private readonly ILogger<NotificationRuleConfigurationProvider> _logger;

    /// <summary>Initializes a new instance of the <see cref="NotificationRuleConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="writer">Writes each rule's description in the unit of the rule's save (FDW-7203).</param>
    /// <param name="reader">Reads the descriptions of the rules a read has just composed, once for the set (FDW-7203).</param>
    /// <param name="queries">The query parts a list search over the rules' descriptions and the list's joined read of them are made of (FDW-8145).</param>
    public NotificationRuleConfigurationProvider(
        ILogger<NotificationRuleConfigurationProvider> logger,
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
        _logger = logger ?? NullLogger<NotificationRuleConfigurationProvider>.Instance;
        _rows = new ConfigurationRowReader(gatewayProvider, dataStoreName, pathName, containerName, _logger.ForOwner<ConfigurationRowReader>());
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<INotificationRuleImplementationConfiguration>> GetHeard(Guid tenantId, string name, CancellationToken cancellationToken = default)
    {
        var rows = await _rows.All(
            new FilterCondition { PropertyName = nameof(NotificationRuleDomainConfiguration.Name), Operator = FilterOperators.ByName("Equal"), Value = name },
            cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var named) || named is null)
        {
            return rows.PassUp<INotificationRuleImplementationConfiguration>();
        }

        var chosen = NotificationRuleTenancy.Choose(named, name, tenantId, _logger);
        return chosen.HasSucceeded(out var id) && !chosen.IsNone
            ? await Get(id, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false)
            : chosen.PassUp<INotificationRuleImplementationConfiguration>();
    }

    /// <inheritdoc />
    public IReadOnlyList<string> SearchedFields { get; } = [nameof(NotificationRuleDomainConfiguration.Name)];

    /// <inheritdoc />
    public string DescriptionType => OwnType;

    /// <inheritdoc />
    public IReadOnlyList<string> ContainedDescriptionTypes { get; } = [];

    /// <inheritdoc />
    public IDescriptionQueries Descriptions => _queries;

    /// <inheritdoc />
    public void SetOwnText(NotificationRuleDomainConfiguration record, string text) => record.Description = text;

    /// <inheritdoc />
    /// <remarks>
    /// A rule whose tenant cannot use its channel is refused, and the unit rolls back. A rule saved with no text removes the one it had; nothing invents one.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Written(INotificationRuleImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        var usable = await NotificationChannelChoice.Check(unit, _target, record.Id, [record.NotificationServiceName], _logger, cancellationToken).ConfigureAwait(false);
        return usable.IsSuccess
            ? await _writer.Describe(OwnType, DescriptionSubType, record.Id, record.Name, record.Description, unit, cancellationToken).ConfigureAwait(false)
            : usable;
    }

    /// <inheritdoc />
    /// <remarks>A rule with no description row keeps an empty description; no other language's text and no column stands in for it.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Read(IReadOnlyList<INotificationRuleImplementationConfiguration> records, DateTimeOffset? asOf, CancellationToken cancellationToken = default)
        => _reader.Fill(OwnType, DescriptionSubType, records, rule => rule.Id, (rule, text) => rule.Description = text, cancellationToken);

    /// <inheritdoc />
    /// <remarks>A rule's descriptions name it, so they go with it, in every language, before it is retired.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.DeleteAbout(OwnType, memberId, unit, cancellationToken);
}

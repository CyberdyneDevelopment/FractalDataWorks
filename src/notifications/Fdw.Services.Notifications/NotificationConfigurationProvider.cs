using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Commands;
using Fdw.Services.Notifications.Configuration;
using Fdw.Services.Notifications.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Notifications;

/// <summary>Supplies the Notification configuration.</summary>
/// <remarks>
/// A notification's <c>Description</c> is not a column of <c>notify.Notification</c> (FDW-7203, a group of FDW-6208): it is a row of the descriptions table under the
/// description type <c>Notification</c>, written in the unit of the notification's save, filled once for every set of composed notifications, joined to its row in
/// every page of domain records this provider reads (FDW-8145), and removed with the notification. A list search finds a notification by its name and its description.
/// Only a notification whose kind implements <see cref="IDescribedConfiguration"/> carries the text on its implementation record; one of a kind that keeps none is saved without
/// writing a description and read without one.
/// </remarks>
public sealed class NotificationConfigurationProvider
    : DomainConfigurationProviderBase<INotificationImplementationConfiguration, NotificationDomainConfiguration>,
      INotificationConfigurationProvider,
      IConfigurationWriteObserver<INotificationImplementationConfiguration>,
      IConfigurationReadObserver<INotificationImplementationConfiguration>,
      IConfigurationOwnText<NotificationDomainConfiguration>,
      IReferencedConfigurationProvider<INotificationImplementationConfiguration>,
      IConfigurationTableCarriesTenant
{
    private const string OwnType = NotificationDescriptionType.OptionName;
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly IDescriptionWriter _writer;
    private readonly IDescriptionReader _reader;
    private readonly IDescriptionQueries _queries;
    private readonly ConfigurationRowReader _rows;
    private readonly ILogger<NotificationConfigurationProvider> _logger;

    /// <summary>Initializes a new instance of the <see cref="NotificationConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="writer">Writes each notification's description in the unit of the notification's save (FDW-7203).</param>
    /// <param name="reader">Reads the descriptions of the notifications a read has just composed, once for the set (FDW-7203).</param>
    /// <param name="queries">The query parts a list search over the notifications' descriptions and the list's joined read of them are made of (FDW-8145).</param>
    public NotificationConfigurationProvider(
        ILogger<NotificationConfigurationProvider> logger,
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
        _logger = logger ?? NullLogger<NotificationConfigurationProvider>.Instance;
        _rows = new ConfigurationRowReader(gatewayProvider, dataStoreName, pathName, containerName, _logger.ForOwner<ConfigurationRowReader>());
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<INotificationImplementationConfiguration>> GetInTenant(string name, Guid tenantId, CancellationToken cancellationToken = default)
    {
        var rows = await _rows.All(NotificationChannelChoice.Candidates(name, tenantId), cancellationToken).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var candidates) || candidates is null)
        {
            return rows.PassUp<INotificationImplementationConfiguration>();
        }

        var chosen = NotificationChannelChoice.Choose(candidates, name, tenantId, _logger);
        return !chosen.HasSucceeded(out var id)
            ? chosen.PassUp<INotificationImplementationConfiguration>()
            : (await Get(id, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false))
                .WhenAbsent(() => NotificationChannelChoice.NotInTenant<INotificationImplementationConfiguration, NotificationConfigurationProvider>(name, tenantId, _logger));
    }

    /// <inheritdoc />
    public IReadOnlyList<string> SearchedFields { get; } = [nameof(NotificationDomainConfiguration.Name)];

    /// <inheritdoc />
    public string DescriptionType => OwnType;

    /// <inheritdoc />
    public IReadOnlyList<string> ContainedDescriptionTypes { get; } = [];

    /// <inheritdoc />
    public IDescriptionQueries Descriptions => _queries;

    /// <inheritdoc />
    public void SetOwnText(NotificationDomainConfiguration record, string text) => record.Description = text;

    /// <inheritdoc />
    /// <remarks>A notification of a kind that keeps a description, saved with no text, removes the one it had; nothing invents one. A kind that keeps none writes nothing.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Written(INotificationImplementationConfiguration record, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => record is IDescribedConfiguration described
            ? _writer.Describe(OwnType, DescriptionSubType, record.Id, record.Name, described.Description, unit, cancellationToken)
            : Task.FromResult(Result.Succeeded());

    /// <inheritdoc />
    /// <remarks>A notification with no description row keeps an empty description; no other language's text and no column stands in for it.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Read(IReadOnlyList<INotificationImplementationConfiguration> records, DateTimeOffset? asOf, CancellationToken cancellationToken = default)
        => _reader.Fill(OwnType, DescriptionSubType, records, notification => notification.Id, Describe, cancellationToken);

    private static void Describe(INotificationImplementationConfiguration notification, string text)
    {
        if (notification is IDescribedConfiguration described)
            described.Description = text;
    }

    /// <inheritdoc />
    /// <remarks>A notification's descriptions name it, so they go with it, in every language, before it is retired.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => _writer.DeleteAbout(OwnType, memberId, unit, cancellationToken);
}

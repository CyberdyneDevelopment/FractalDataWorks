using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Apps.Configuration;
using Fdw.Services.Apps.Logging;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Apps;

/// <summary>Supplies the apps that are available, found by name or by slug, and refuses a name or a slug that already finds another app (FDW-9993, FDW-10001).</summary>
public sealed class AppConfigurationProvider
    : DomainConfigurationProviderBase<IAppImplementationConfiguration, AppDomainConfiguration>,
      IAppConfigurationProvider,
      IConfigurationWritePreparer<IAppImplementationConfiguration>,
      IReferencedConfigurationProvider<IAppImplementationConfiguration>,
      IConfigurationTableCarriesTenant,
      IConfigurationFieldSearch
{
    // The app being written and one of the same name are passed over below, so a third row is what shows that another app is found.
    private const int HolderBesidesTheTwoPassedOver = 3;

    private readonly ILogger<AppConfigurationProvider> _logger;
    private readonly DataStoreTarget _links;

    /// <summary>The fields a search of the apps reads.</summary>
    public IReadOnlyList<string> SearchedFields { get; } = [nameof(AppDomainConfiguration.Name)];

    /// <summary>Initializes a new instance of the <see cref="AppConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    /// <param name="linkContainerName">The container, on the same path, of the things each app holds (FDW-10000).</param>
    public AppConfigurationProvider(
        ILogger<AppConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName,
        string linkContainerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
        _logger = logger ?? NullLogger<AppConfigurationProvider>.Instance;
        _links = new DataStoreTarget(dataStoreName, pathName, linkContainerName);
    }

    /// <summary>Takes everything out of an app that is being deleted, in the unit that deletes it (FDW-10000).</summary>
    /// <param name="memberId">The durable id of the app.</param>
    /// <param name="unit">The unit the delete runs in.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, also when the app holds nothing; otherwise the failure that stops the delete.</returns>
    /// <remarks>It closes the links the caller's session can change. One left in another tenant has no effect, because only apps that are there are listed.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> RemoveReferences(Guid memberId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        => (await unit.Write(
            new ConfigurationRetireCommand(new Dictionary<string, object?>(StringComparer.Ordinal) { [nameof(AppResourceRow.AppId)] = memberId }, markDeleted: true),
            _links, cancellationToken).ConfigureAwait(false)).WithoutValue();

    /// <summary>Refuses an app whose name or slug already finds another app the caller can read.</summary>
    /// <param name="record">The app about to be written.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when the name and the slug find no other app; otherwise the refusal, and nothing is written.</returns>
    /// <remarks>
    /// The platform's apps are read by every tenant, so a tenant cannot take the name or the slug of one for a slug either: one search finds an app by name or by slug, and it would then find two. A write into a caller's own unit is not
    /// prepared; the unique index on the slug and the tenant refuses a slug taken in the same tenant there, and between two writes at the same moment.
    /// </remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Prepare(IAppImplementationConfiguration record, CancellationToken cancellationToken = default)
    {
        // An app with no slug is the validator's to refuse, with its own message.
        if (string.IsNullOrEmpty(record.Slug))
            return Result.Succeeded();

        var page = await Get(
            new DomainQuery(
                new FilterExpression
                {
                    Root = new FilterGroup
                    {
                        Operator = LogicalOperator.Or,
                        Nodes =
                        [
                            Holds(nameof(AppDomainConfiguration.Slug), record.Slug),
                            Holds(nameof(AppDomainConfiguration.Slug), record.Name),
                            Holds(nameof(AppDomainConfiguration.Name), record.Slug),
                        ],
                    },
                },
                null, 0, HolderBesidesTheTwoPassedOver, false, null),
            cancellationToken).ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue))
            return page.PassUp();

        // A row of the same name is the app this write changes, or a name the base refuses; either way it is not a second app the text finds.
        await foreach (var holder in pageValue!.Items.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (holder.Id != record.Id && !string.Equals(holder.Name, record.Name, StringComparison.OrdinalIgnoreCase))
                return Failure.From(Refusal(record, holder));
        }

        AppLog<AppConfigurationProvider>.SlugFree(_logger, record.Slug, record.Name);
        return pageValue.Outcome;
    }

    private static FilterCondition Holds(string field, string text)
        => new() { PropertyName = field, Operator = FilterOperators.ByName("Equal"), Value = text };

    [ReturnsResultCodeRange(41301, 41302)]
    private IGenericMessage Refusal(IAppImplementationConfiguration record, AppDomainConfiguration holder)
    {
        if (string.Equals(holder.Slug, record.Slug, StringComparison.OrdinalIgnoreCase))
            return AppLog<AppConfigurationProvider>.SlugTaken(_logger, record.Name, record.Slug, holder.Name);

        return AppLog<AppConfigurationProvider>.NameOrSlugFindsAnother(
            _logger, record.Name, string.Equals(holder.Name, record.Slug, StringComparison.OrdinalIgnoreCase) ? record.Slug : record.Name, holder.Name);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data.Abstractions;
using Fdw.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Descriptions;
using Fdw.Services.Descriptions.Abstractions;
using Fdw.Services.Notifications.Abstractions;
using Fdw.Services.Notifications.Configuration;
using Fdw.Services.Notifications.Endpoints;
using Fdw.Services.Notifications.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Notifications;

/// <summary>
/// Reads the notification lists and their members from <c>notify.NotificationList</c> and <c>notify.NotificationListMember</c> (FDW-2931).
/// </summary>
/// <remarks>A list's description is not a column of <c>notify.NotificationList</c> (FDW-7203, a group of FDW-6208): it is a row of the descriptions table under the description type
/// <c>NotificationList</c>, and the read fills it once for every list it reads. Nothing in FDW writes a list, so nothing here writes or removes one.</remarks>
public sealed class NotificationLists : INotificationLists
{
    private const string PathName = "notify";
    private const string ListTable = "NotificationList";
    private const string MemberTable = "NotificationListMember";
    private const string DescriptionType = NotificationListDescriptionType.OptionName;
    private const string DescriptionSubType = DescriptionTextSubType.OptionName;

    private readonly IConfigurationGatewayProvider _gateways;
    private readonly string _dataStoreName;
    private readonly IDescriptionReader _reader;
    private readonly IDescriptionQueries _queries;
    private readonly ILogger<NotificationLists> _logger;

    /// <summary>Initializes a new instance of the <see cref="NotificationLists"/> class.</summary>
    /// <param name="gateways">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection the lists are kept on.</param>
    /// <param name="reader">Reads the descriptions of the lists a read has just made, once for the set (FDW-7203).</param>
    /// <param name="queries">Supplies the condition that finds a list by its description in the query that reads the lists (FDW-8147).</param>
    /// <param name="logger">The logger.</param>
    public NotificationLists(
        IConfigurationGatewayProvider gateways, string dataStoreName, IDescriptionReader reader, IDescriptionQueries queries, ILogger<NotificationLists>? logger)
    {
        _gateways = gateways;
        _dataStoreName = dataStoreName;
        _reader = reader;
        _queries = queries;
        _logger = logger ?? NullLogger<NotificationLists>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<NotificationListSummaryDto>>> List(
        IReadOnlyCollection<Guid> ids, DomainSearch? search, CancellationToken cancellationToken = default)
    {
        var gateway = _gateways.Get(_dataStoreName);
        if (gateway.IsFailure || gateway.Value is not { } resolved)
        {
            return GenericResult<IReadOnlyList<NotificationListSummaryDto>>.Failure(
                NotificationListLog.ReadFailed(_logger, "The configuration store", gateway.CurrentMessage));
        }

        var lists = await Selected(resolved, ids, search, cancellationToken).ConfigureAwait(false);
        if (lists.IsFailure || lists.Value is not { } foundLists)
        {
            return lists.ToNewResult<IReadOnlyList<NotificationListSummaryDto>>();
        }

        var described = await _reader.Fill(DescriptionType, DescriptionSubType, foundLists, list => list.Id, (list, text) => list.Description = text, cancellationToken).ConfigureAwait(false);
        if (described.IsFailure)
        {
            return GenericResult<IReadOnlyList<NotificationListSummaryDto>>.Failure(
                NotificationListLog.ReadFailed(_logger, "The notification lists' descriptions", described.CurrentMessage));
        }

        var members = await Current<NotificationListMemberConfiguration>(resolved, MemberTable, cancellationToken).ConfigureAwait(false);
        if (members.IsFailure || members.Value is not { } foundMembers)
        {
            return members.ToNewResult<IReadOnlyList<NotificationListSummaryDto>>();
        }

        var enabledPerList = foundMembers.Where(member => member.IsEnabled).GroupBy(member => member.NotificationListId).ToDictionary(group => group.Key, group => group.Count());
        var summaries = foundLists
            .OrderBy(list => list.Name, StringComparer.Ordinal)
            .Select(list => new NotificationListSummaryDto
            {
                Id = list.Id, Name = list.Name, Description = list.Description, IsEnabled = list.IsEnabled,
                MemberCount = enabledPerList.TryGetValue(list.Id, out var count) ? count : 0,
            })
            .ToList();

        NotificationListLog.ListsRead(_logger, summaries.Count, foundMembers.Count);
        return GenericResult<IReadOnlyList<NotificationListSummaryDto>>.Success(summaries);
    }

    // The current lists the request selects, in one query: those it asks for by identity, and those whose name says the searched text or whose description does,
    // as far as the search reaches (FDW-8147).
    private async Task<IGenericResult<IReadOnlyList<NotificationListConfiguration>>> Selected(
        IConfigurationGateway gateway, IReadOnlyCollection<Guid> ids, DomainSearch? search, CancellationToken cancellationToken)
    {
        var condition = await Condition(ids, search, cancellationToken).ConfigureAwait(false);
        if (condition.IsFailure || condition.Value is not { } root)
            return condition.ToNewResult<IReadOnlyList<NotificationListConfiguration>>();

        var read = await gateway.Execute<IEnumerable<NotificationListConfiguration>>(
            new QueryCommand<NotificationListConfiguration> { Filter = new FilterExpression { Root = root } },
            new DataStoreTarget(_dataStoreName, PathName, ListTable),
            cancellationToken).ConfigureAwait(false);
        return read.IsSuccess && read.Value is { } rows
            ? GenericResult<IReadOnlyList<NotificationListConfiguration>>.Success([.. rows])
            : GenericResult<IReadOnlyList<NotificationListConfiguration>>.Failure(NotificationListLog.ReadFailed(_logger, ListTable, read.CurrentMessage));
    }

    // Current and not deleted, of the identities asked for, and found by the search: a search's text in the name, or the conditions the descriptions service
    // states for a description that says it.
    private async Task<IGenericResult<IFilterNode>> Condition(IReadOnlyCollection<Guid> ids, DomainSearch? search, CancellationToken cancellationToken)
    {
        List<IFilterNode> all =
        [
            new FilterCondition { PropertyName = "IsCurrent", Operator = FilterOperators.ByName("Equal"), Value = true },
            new FilterCondition { PropertyName = "IsDeleted", Operator = FilterOperators.ByName("Equal"), Value = false },
        ];
        if (ids.Count > 0)
            all.Add(new FilterCondition { PropertyName = "Id", Operator = FilterOperators.ByName("In"), Value = ids.Cast<object?>().ToList() });

        if (search is not null)
        {
            var described = await _queries.Matching("Id", DescriptionType, [], search, cancellationToken).ConfigureAwait(false);
            if (described.IsFailure || described.Value is not { } descriptionNodes)
                return described.ToNewResult<IFilterNode>();

            all.Add(new FilterGroup
            {
                Operator = LogicalOperator.Or,
                Nodes = [new FilterCondition { PropertyName = "Name", Operator = search.Match, Value = search.Text }, .. descriptionNodes],
            });
        }

        return GenericResult<IFilterNode>.Success(new FilterGroup { Operator = LogicalOperator.And, Nodes = all });
    }

    // The current, not-deleted rows of one table, or the failure to read them.
    private async Task<IGenericResult<IReadOnlyList<TRow>>> Current<TRow>(
        IConfigurationGateway gateway, string table, CancellationToken cancellationToken)
    {
        var read = await gateway.Execute<IEnumerable<TRow>>(
            Query.From<TRow>(_dataStoreName, PathName, table).Where("IsCurrent", true).Where("IsDeleted", false).Build(),
            cancellationToken).ConfigureAwait(false);
        return read.IsSuccess && read.Value is { } rows
            ? GenericResult<IReadOnlyList<TRow>>.Success([.. rows])
            : GenericResult<IReadOnlyList<TRow>>.Failure(NotificationListLog.ReadFailed(_logger, table, read.CurrentMessage));
    }
}

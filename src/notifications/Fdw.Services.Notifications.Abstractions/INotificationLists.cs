using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Notifications.Endpoints;

namespace Fdw.Services.Notifications.Abstractions;

/// <summary>
/// Reads the notification lists kept in the configuration store (FDW-2931).
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface INotificationLists
{
    /// <summary>
    /// Lists the current notification lists a request selects, in name order, each with its description and the number of enabled members it holds. The search is in
    /// the one query that reads the lists (FDW-8147): a list is found by its name and, as far as the <c>DescriptionSearchReach</c> setting reaches, its description.
    /// </summary>
    /// <param name="ids">The lists asked for by identity; empty for any.</param>
    /// <param name="search">The text looked for and how; null when the request searches nothing.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The lists, none when the store holds none that the request selects; a failure when the store, the search or a description cannot be read.</returns>
    Task<Result<IReadOnlyList<NotificationListSummaryDto>>> List(
        IReadOnlyCollection<Guid> ids, DomainSearch? search, CancellationToken cancellationToken = default);
}

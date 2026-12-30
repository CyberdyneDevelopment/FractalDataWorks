using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Configuration;

/// <summary>Reads every member of a domain that a request asks for by identity and by search, for a list that answers all it finds (FDW-8147).</summary>
public static class DomainMemberReads
{
    // A list that answers every match asks for every row: the read takes one past the page to learn whether more follow, so the largest page it takes is one less
    // than the largest number.
    private const int EveryRow = int.MaxValue - 1;

    /// <summary>
    /// Reads every member the identities and the search select, composed, in one query on the domain table: the search condition is in that query, and a member's own
    /// description, when its domain reads one with its row, is read in it too.
    /// </summary>
    /// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
    /// <param name="members">The domain's paged member read.</param>
    /// <param name="ids">The members asked for by identity; empty for any.</param>
    /// <param name="search">The text looked for and how; null when the list searches nothing.</param>
    /// <param name="levels">How many levels of child collections to read under each member; see <see cref="ConfigurationLevels"/>.</param>
    /// <param name="options">Whether the members another domain supplies are filled, and so whether a description is read.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The members, in the order of the domain's declared keys; or the failure of the query or of a member's composition.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Task<Result<IReadOnlyList<TImplementationConfiguration>>> ReadEvery<TImplementationConfiguration>(
        this IDomainMemberPageProvider<TImplementationConfiguration> members,
        IReadOnlyCollection<Guid> ids,
        DomainSearch? search,
        int levels,
        ConfigurationReadOptions options,
        CancellationToken cancellationToken = default)
        where TImplementationConfiguration : IImplementationConfiguration
        => members.ReadEvery(Identities(ids), search, levels, options, cancellationToken);

    /// <summary>
    /// Reads every member a filter on the domain record and a search select, composed, in one query on the domain table, as the read by identity does; for a list
    /// whose search reaches fields the caller filters on itself, such as one that searches names only.
    /// </summary>
    /// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
    /// <param name="members">The domain's paged member read.</param>
    /// <param name="filter">Which members, by fields of the domain record; null for any.</param>
    /// <param name="search">The text looked for and how; null when the list searches nothing.</param>
    /// <param name="levels">How many levels of child collections to read under each member; see <see cref="ConfigurationLevels"/>.</param>
    /// <param name="options">Whether the members another domain supplies are filled, and so whether a description is read.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The members, in the order of the domain's declared keys; or the failure of the query or of a member's composition.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IReadOnlyList<TImplementationConfiguration>>> ReadEvery<TImplementationConfiguration>(
        this IDomainMemberPageProvider<TImplementationConfiguration> members,
        IFilterExpression? filter,
        DomainSearch? search,
        int levels,
        ConfigurationReadOptions options,
        CancellationToken cancellationToken = default)
        where TImplementationConfiguration : IImplementationConfiguration
    {
        var page = await members.Get(new DomainQuery(filter, null, 0, EveryRow, false, search), levels, options, cancellationToken).ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue) || pageValue is not { } read)
            return page.PassUp<IReadOnlyList<TImplementationConfiguration>>();

        List<TImplementationConfiguration> found = [];
        await foreach (var member in read.Items.WithCancellation(cancellationToken).ConfigureAwait(false))
            found.Add(member);

        return !read.Outcome.IsSuccess
            ? read.Outcome.PassUp<IReadOnlyList<TImplementationConfiguration>>()
            : Result<IReadOnlyList<TImplementationConfiguration>>.Succeeded(found, [.. page.Messages]);
    }

    /// <summary>Reads every record of a domain in one query, in the order of the domain's declared keys; no implementation is read (FDW-10850).</summary>
    /// <typeparam name="TDomain">The domain's record.</typeparam>
    /// <param name="records">The domain's record read.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The records the caller may see, or the failure of the query.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IReadOnlyList<TDomain>>> ReadEveryRecord<TDomain>(this IDomainRecordProvider<TDomain> records, CancellationToken cancellationToken = default)
        where TDomain : class, IDomainConfiguration
    {
        var page = await records.Get(new DomainQuery(null, null, 0, EveryRow, false, null), cancellationToken).ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue) || pageValue is not { } read)
            return page.PassUp<IReadOnlyList<TDomain>>();

        List<TDomain> found = [];
        await foreach (var record in read.Items.WithCancellation(cancellationToken).ConfigureAwait(false))
            found.Add(record);

        return !read.Outcome.IsSuccess
            ? read.Outcome.PassUp<IReadOnlyList<TDomain>>()
            : Result<IReadOnlyList<TDomain>>.Succeeded(found);
    }

    // The members asked for by identity, or none when the request asks for any.
    private static FilterExpression? Identities(IReadOnlyCollection<Guid> ids) => ids.Count == 0
        ? null
        : new FilterExpression
        {
            Root = new FilterCondition { PropertyName = nameof(DomainConfiguration.Id), Operator = FilterOperators.ByName("In"), Value = ids.Cast<object?>().ToList() },
        };
}

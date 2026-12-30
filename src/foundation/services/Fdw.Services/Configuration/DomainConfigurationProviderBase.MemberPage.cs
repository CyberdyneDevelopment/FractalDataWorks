using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration.Logging;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Configuration;

// The pages a domain query chooses: the read of the rows both kinds of page share, and the page of composed members (FDW-8146).
public abstract partial class DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>
    : IDomainMemberPageProvider<TImplementationConfiguration>
{
    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ConfigurationPage<TImplementationConfiguration>>> Get(
        DomainQuery query, int levels, ConfigurationReadOptions options, CancellationToken ct = default)
    {
        if (levels < 0)
            return Failure.From(DefaultConfigurationProviderLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.ReadArgumentOutOfRange(_logger, typeof(TImplementationConfiguration).Name, nameof(levels), levels));

        var queried = await QueriedRows(query, JoinsComposedText(options), ct).ConfigureAwait(false);
        if (!queried.HasSucceeded(out var queriedValue) || queriedValue is not { } read) return queried.PassUp<ConfigurationPage<TImplementationConfiguration>>();

        var composed = await PageMembers([.. read.Rows.Take(query.Take)], levels, options, read.Texts, ct).ConfigureAwait(false);
        if (!composed.HasSucceeded(out var composedValue) || composedValue is not { } members) return composed.PassUp<ConfigurationPage<TImplementationConfiguration>>();

        // Counted after the members are read, so a member deleted while the page was read is not counted.
        var total = await Total(read.Gateway, read.Asked, ct).ConfigureAwait(false);
        if (!total.HasSucceeded(out var totalValue)) return total.PassUp<ConfigurationPage<TImplementationConfiguration>>();

        DefaultConfigurationProviderLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.DomainPageRead(
            _logger, typeof(TImplementationConfiguration).Name, query.Skip, query.Take, members.Count,
            totalValue is { } counted ? counted.ToString(CultureInfo.InvariantCulture) : "not asked");
        return Result<ConfigurationPage<TImplementationConfiguration>>.Succeeded(new ConfigurationPage<TImplementationConfiguration>(query.Skip, query.Take, read.Rows.Count > query.Take, _ => members.ToAsyncEnumerable(), totalValue), [.. composed.Messages]);
    }

    // The rows a domain query selects, one past the page among them: the query is checked, its search turned into its filter, and the domain table read.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ConfigurationQueriedRows<TDomain>>> QueriedRows(DomainQuery query, bool joinsText, CancellationToken ct)
    {
        var stated = PageStated(query);
        if (!stated.IsSuccess) return stated.PassUp<ConfigurationQueriedRows<TDomain>>();

        var keys = KeyFields();
        if (!keys.HasSucceeded(out var keysValue) || keysValue is not { } keyFields) return keys.PassUp<ConfigurationQueriedRows<TDomain>>();

        var gateway = _gatewayProvider.Get(DataStoreName);
        if (!gateway.HasSucceeded(out var gatewayValue) || gatewayValue is not { } store) return gateway.PassUp<ConfigurationQueriedRows<TDomain>>();

        // A filter on the records' own description is answered in the same query (FDW-8148), as a search is.
        var described = await ConfigurationDescribedFiltering.Resolved(query, this, typeof(TDomain).Name, _logger, ct).ConfigureAwait(false);
        if (!described.HasSucceeded(out var describedValue) || describedValue is not { } filtered) return described.PassUp<ConfigurationQueriedRows<TDomain>>();

        var searched = await ConfigurationListSearching.Searched(filtered, this, typeof(TDomain).Name, ImplementationSearchNodes, _logger, ct).ConfigureAwait(false);
        if (!searched.HasSucceeded(out var searchedValue) || searchedValue is not { } asked) return searched.PassUp<ConfigurationQueriedRows<TDomain>>();

        var rows = await ListRows(store, _commands.Get(DataStoreName, PathName, asked, keyFields, store.SystemContextTenant), joinsText, query.Take, ct).ConfigureAwait(false);
        if (!rows.HasSucceeded(out var rowsValue) || rowsValue is not { } found) return rows.PassUp<ConfigurationQueriedRows<TDomain>>();

        return found.Rows is { } listed
            ? Result<ConfigurationQueriedRows<TDomain>>.Succeeded(new ConfigurationQueriedRows<TDomain>(store, asked, listed, found.Texts))
            : Failure.From(DefaultConfigurationProviderLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.DomainPageReturnedNoResult(_logger, typeof(TDomain).Name, query.Skip, query.Take));
    }

    // A page states where it starts and holds at least one member; one row more than the most it can hold is read.
    [ReturnsResultCodes(20003)]
    private Result PageStated(DomainQuery query)
    {
        if (query.Skip < 0)
            return Failure.From(DefaultConfigurationProviderLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.ReadArgumentOutOfRange(_logger, typeof(TDomain).Name, nameof(query.Skip), query.Skip));

        return query.Take is < 1 or int.MaxValue
            ? Failure.From(DefaultConfigurationProviderLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.ReadArgumentOutOfRange(_logger, typeof(TDomain).Name, nameof(query.Take), query.Take))
            : Result.Succeeded();
    }

    // The members of a page's rows, each composed with its row and then filled as the read states. A row with no member is read again, and only one that is
    // gone is left out.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<List<TImplementationConfiguration>>> PageMembers(
        List<TDomain> rows, int levels, ConfigurationReadOptions options, IReadOnlyDictionary<Guid, string>? texts, CancellationToken ct)
    {
        var (attached, leftOut) = LeaveOutUnattached(rows);
        var sets = await ReadSets(attached, levels, ct).ConfigureAwait(false);
        if (!sets.HasSucceeded(out var setsValue) || setsValue is not { } set) return sets.PassUp<List<TImplementationConfiguration>>();

        var members = new List<TImplementationConfiguration>(attached.Count);
        foreach (var row in attached)
        {
            var loaded = await Compose(row, _ => FromSet(set, row, ct), levels, null, options, ct).ConfigureAwait(false);
            if (!loaded.HasSucceeded(out var loadedValue)) return loaded.PassUp<List<TImplementationConfiguration>>();
            if (loadedValue is { } member)
            {
                members.Add(member);
                continue;
            }

            var gone = await LeftOutOnlyWhenGone(row, ct).ConfigureAwait(false);
            if (!gone.IsSuccess) return gone.PassUp<List<TImplementationConfiguration>>();
        }

        var filled = await FillOrLeaveOut(members, null, options, texts, ct).ConfigureAwait(false);
        if (!filled.IsSuccess) return filled.PassUp<List<TImplementationConfiguration>>();

        DefaultConfigurationProviderLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.DomainListComposed(_logger, typeof(TImplementationConfiguration).Name, rows.Count, members.Count);
        return Result<List<TImplementationConfiguration>>.Succeeded(members, [.. leftOut]);
    }

    // Success when the row that had no member is gone or no longer current: it was deleted between the read of the page's rows and the read of their
    // implementations. A row that is still current has no implementation row, and the page that holds it is refused.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> LeftOutOnlyWhenGone(TDomain row, CancellationToken ct)
    {
        var current = await DomainRow(_commands.Get(DataStoreName, PathName, row.Id), row.Id.ToString(), ct).ConfigureAwait(false);
        if (!current.HasSucceeded(out var currentValue)) return current.PassUp();
        if (currentValue is not null)
            return Failure.From(DefaultConfigurationProviderLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.ListedMemberWithoutImplementation(_logger, typeof(TImplementationConfiguration).Name, row.Name, row.Id));

        DefaultConfigurationProviderLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.ListedMemberGone(_logger, typeof(TImplementationConfiguration).Name, row.Name, row.Id);
        return Result.Succeeded();
    }
}

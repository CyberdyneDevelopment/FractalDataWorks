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
    public async Task<IGenericResult<ConfigurationPage<TImplementationConfiguration>>> Get(
        DomainQuery query, int levels, ConfigurationReadOptions options, CancellationToken ct = default)
    {
        if (levels < 0)
            return GenericResult<ConfigurationPage<TImplementationConfiguration>>.Failure(
                DefaultConfigurationProviderLog.ReadArgumentOutOfRange(_logger, typeof(TImplementationConfiguration).Name, nameof(levels), levels));

        var queried = await QueriedRows(query, JoinsComposedText(options), ct).ConfigureAwait(false);
        if (queried.IsFailure || queried.Value is not { } read) return queried.ToNewResult<ConfigurationPage<TImplementationConfiguration>>();

        var composed = await PageMembers([.. read.Rows.Take(query.Take)], levels, options, read.Texts, ct).ConfigureAwait(false);
        if (composed.IsFailure || composed.Value is not { } members) return composed.ToNewResult<ConfigurationPage<TImplementationConfiguration>>();

        // Counted after the members are read, so a member deleted while the page was read is not counted.
        var total = await Total(read.Gateway, read.Asked, ct).ConfigureAwait(false);
        if (total.IsFailure) return total.ToNewResult<ConfigurationPage<TImplementationConfiguration>>();

        DefaultConfigurationProviderLog.DomainPageRead(
            _logger, typeof(TImplementationConfiguration).Name, query.Skip, query.Take, members.Count,
            total.Value is { } counted ? counted.ToString(CultureInfo.InvariantCulture) : "not asked");
        return GenericResult<ConfigurationPage<TImplementationConfiguration>>.Success(
            new ConfigurationPage<TImplementationConfiguration>(query.Skip, query.Take, read.Rows.Count > query.Take, _ => members.ToAsyncEnumerable(), total.Value),
            composed.Messages);
    }

    // The rows a domain query selects, one past the page among them: the query is checked, its search turned into its filter, and the domain table read.
    private async Task<IGenericResult<ConfigurationQueriedRows<TDomain>>> QueriedRows(DomainQuery query, bool joinsText, CancellationToken ct)
    {
        var stated = PageStated(query);
        if (stated.IsFailure) return stated.ToNewResult<ConfigurationQueriedRows<TDomain>>();

        var keys = KeyFields();
        if (keys.IsFailure || keys.Value is not { } keyFields) return keys.ToNewResult<ConfigurationQueriedRows<TDomain>>();

        var gateway = _gatewayProvider.Get(DataStoreName);
        if (gateway.IsFailure || gateway.Value is not { } store) return gateway.ToNewResult<ConfigurationQueriedRows<TDomain>>();

        // A filter on the records' own description is answered in the same query (FDW-8148), as a search is.
        var described = await ConfigurationDescribedFiltering.Resolved(query, this, typeof(TDomain).Name, _logger, ct).ConfigureAwait(false);
        if (described.IsFailure || described.Value is not { } filtered) return described.ToNewResult<ConfigurationQueriedRows<TDomain>>();

        var searched = await ConfigurationListSearching.Searched(filtered, this, typeof(TDomain).Name, ImplementationSearchNodes, _logger, ct).ConfigureAwait(false);
        if (searched.IsFailure || searched.Value is not { } asked) return searched.ToNewResult<ConfigurationQueriedRows<TDomain>>();

        var rows = await ListRows(store, _commands.Get(DataStoreName, PathName, asked, keyFields, store.SystemContextTenant), joinsText, query.Take, ct).ConfigureAwait(false);
        if (rows.IsFailure || rows.Value is not { } found) return rows.ToNewResult<ConfigurationQueriedRows<TDomain>>();

        return found.Rows is { } listed
            ? GenericResult<ConfigurationQueriedRows<TDomain>>.Success(new ConfigurationQueriedRows<TDomain>(store, asked, listed, found.Texts))
            : GenericResult<ConfigurationQueriedRows<TDomain>>.Failure(
                DefaultConfigurationProviderLog.DomainPageReturnedNoResult(_logger, typeof(TDomain).Name, query.Skip, query.Take));
    }

    // A page states where it starts and holds at least one member; one row more than the most it can hold is read.
    private IGenericResult PageStated(DomainQuery query)
    {
        if (query.Skip < 0)
            return GenericResult.Failure(
                DefaultConfigurationProviderLog.ReadArgumentOutOfRange(_logger, typeof(TDomain).Name, nameof(query.Skip), query.Skip));

        return query.Take is < 1 or int.MaxValue
            ? GenericResult.Failure(DefaultConfigurationProviderLog.ReadArgumentOutOfRange(_logger, typeof(TDomain).Name, nameof(query.Take), query.Take))
            : GenericResult.Success();
    }

    // The members of a page's rows, each composed with its row and then filled as the read states. A row with no member is read again, and only one that is
    // gone is left out.
    private async Task<IGenericResult<List<TImplementationConfiguration>>> PageMembers(
        List<TDomain> rows, int levels, ConfigurationReadOptions options, IReadOnlyDictionary<Guid, string>? texts, CancellationToken ct)
    {
        var (attached, leftOut) = LeaveOutUnattached(rows);
        var sets = await ReadSets(attached, levels, ct).ConfigureAwait(false);
        if (sets.IsFailure || sets.Value is not { } set) return sets.ToNewResult<List<TImplementationConfiguration>>();

        var members = new List<TImplementationConfiguration>(attached.Count);
        foreach (var row in attached)
        {
            var loaded = await Compose(row, _ => FromSet(set, row), levels, null, options, ct).ConfigureAwait(false);
            if (!loaded.IsSuccess) return loaded.ToNewResult<List<TImplementationConfiguration>>();
            if (loaded.Value is { } member)
            {
                members.Add(member);
                continue;
            }

            var gone = await LeftOutOnlyWhenGone(row, ct).ConfigureAwait(false);
            if (gone.IsFailure) return gone.ToNewResult<List<TImplementationConfiguration>>();
        }

        var filled = await FillOrLeaveOut(members, null, options, texts, ct).ConfigureAwait(false);
        if (filled.IsFailure) return filled.ToNewResult<List<TImplementationConfiguration>>();

        DefaultConfigurationProviderLog.DomainListComposed(_logger, typeof(TImplementationConfiguration).Name, rows.Count, members.Count);
        return GenericResult<List<TImplementationConfiguration>>.Success(members, leftOut);
    }

    // Success when the row that had no member is gone or no longer current: it was deleted between the read of the page's rows and the read of their
    // implementations. A row that is still current has no implementation row, and the page that holds it is refused.
    private async Task<IGenericResult> LeftOutOnlyWhenGone(TDomain row, CancellationToken ct)
    {
        var current = await DomainRow(_commands.Get(DataStoreName, PathName, row.Id), row.Id.ToString(), ct).ConfigureAwait(false);
        if (current.IsFailure) return current;
        if (current.Value is not null)
            return GenericResult.Failure(
                DefaultConfigurationProviderLog.ListedMemberWithoutImplementation(_logger, typeof(TImplementationConfiguration).Name, row.Name, row.Id));

        DefaultConfigurationProviderLog.ListedMemberGone(_logger, typeof(TImplementationConfiguration).Name, row.Name, row.Id);
        return GenericResult.Success();
    }
}

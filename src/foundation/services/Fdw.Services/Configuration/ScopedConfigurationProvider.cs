using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Configuration;

/// <summary>The default <see cref="IScopedConfigurationProvider{TImplementationConfiguration}"/>, over a domain's provider (FDW-10410).</summary>
/// <typeparam name="TImplementationConfiguration">The domain's implementation contract.</typeparam>
/// <typeparam name="TDomain">The domain's record.</typeparam>
internal sealed class ScopedConfigurationProvider<TImplementationConfiguration, TDomain> : IScopedConfigurationProvider<TImplementationConfiguration>
    where TImplementationConfiguration : IImplementationConfiguration
    where TDomain : DomainConfiguration, new()
{
    private readonly DomainConfigurationProviderBase<TImplementationConfiguration, TDomain> _domain;
    private readonly ConfigurationUnitBounds _bounds;
    private readonly IFilterNode _readable;

    /// <summary>Initializes a new instance of the <see cref="ScopedConfigurationProvider{TImplementationConfiguration, TDomain}"/> class.</summary>
    /// <param name="domain">The domain's provider.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="members">The condition a member in the scope meets.</param>
    public ScopedConfigurationProvider(
        DomainConfigurationProviderBase<TImplementationConfiguration, TDomain> domain, ConfigurationScopeBase scope, IFilterNode members)
    {
        _domain = domain;
        Scope = scope;
        _bounds = new ConfigurationUnitBounds(domain, scope, members);
        _readable = scope.PlatformMembers.AreIncluded ? MemberScope.OrPlatform(members) : members;
    }

    /// <inheritdoc />
    public ConfigurationScopeBase Scope { get; }

    /// <inheritdoc />
    public Task<IGenericResult<TImplementationConfiguration>> Get(string nameOrSlug, int levels, CancellationToken cancellationToken = default)
        => One(_domain.NamedOrSlugged(nameOrSlug), nameOrSlug, levels, cancellationToken);

    /// <inheritdoc />
    public Task<IGenericResult<TImplementationConfiguration>> Get(Guid id, int levels, CancellationToken cancellationToken = default)
        => One(_domain.Identified(id), id.ToString("D"), levels, cancellationToken);

    /// <inheritdoc />
    public Task<IGenericResult<ConfigurationPage<TImplementationConfiguration>>> Get(
        DomainQuery query, int levels, ConfigurationReadOptions options, CancellationToken cancellationToken = default)
        => _domain.Get(
            new DomainQuery(query.Filter.Within(_readable), query.Ordering, query.Skip, query.Take, query.IncludeTotal, query.Search), levels, options, cancellationToken);

    /// <inheritdoc />
    public Task<IGenericResult> Create(
        TImplementationConfiguration record, string domain, string implementationName, string name, CancellationToken cancellationToken = default)
        => Make(record, domain, implementationName, name, mayReplace: false, cancellationToken);

    /// <inheritdoc />
    public Task<IGenericResult> Save(
        TImplementationConfiguration record, string domain, string implementationName, string name, CancellationToken cancellationToken = default)
        => Make(record, domain, implementationName, name, mayReplace: true, cancellationToken);

    /// <inheritdoc />
    public Task<IGenericResult> Update(
        TImplementationConfiguration record, string domain, string implementationName, string name, CancellationToken cancellationToken = default)
        => _domain.WriteWithin(_bounds, record, domain, implementationName, name, mayCreate: false, mayReplace: true, cancellationToken);

    /// <inheritdoc />
    public Task<IGenericResult> Delete(Guid id, CancellationToken cancellationToken = default) => _domain.DeleteWithin(_bounds, id, cancellationToken);

    /// <inheritdoc />
    public async Task<IGenericResult> Delete(string nameOrSlug, CancellationToken cancellationToken = default)
    {
        var page = await _domain.Get(OnlyTwo(_domain.NamedOrSlugged(nameOrSlug), _bounds.Members), cancellationToken).ConfigureAwait(false);
        var read = await Read(page, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } rows) return read;

        return rows.Count switch
        {
            0 => GenericResult.Failure(_domain.NothingToDelete(nameOrSlug)),
            1 => await _domain.DeleteWithin(_bounds, rows[0].Id, cancellationToken).ConfigureAwait(false),
            _ => _domain.Ambiguous(nameOrSlug, [.. rows.Select(row => row.Id)]),
        };
    }

    // A member that may be new is given to the scope before the write; one that is there already is held to it by the unit.
    private async Task<IGenericResult> Make(
        TImplementationConfiguration record, string domain, string implementationName, string name, bool mayReplace, CancellationToken cancellationToken)
    {
        var owned = Scope.Own(_domain, record);
        if (owned.IsFailure) return owned;

        using var stated = Scope.State(_domain, record);
        return await _domain.WriteWithin(_bounds, record, domain, implementationName, name, mayCreate: true, mayReplace, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IGenericResult<TImplementationConfiguration>> One(IFilterNode key, string asked, int levels, CancellationToken cancellationToken)
    {
        var page = await _domain.Get(OnlyTwo(key, _readable), levels, ConfigurationReadOptions.Whole, cancellationToken).ConfigureAwait(false);
        var read = await Read(page, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } found) return read.ToNewResult<TImplementationConfiguration>();

        return found.Count switch
        {
            0 => GenericResult<TImplementationConfiguration>.Success(default!, page.Messages),
            1 => GenericResult<TImplementationConfiguration>.Success(found[0]),
            _ => _domain.Ambiguous(asked, [.. found.Select(member => member.Id)]).ToNewResult<TImplementationConfiguration>(),
        };
    }

    // Two are enough to know that a key is not one member's.
    private static DomainQuery OnlyTwo(IFilterNode key, IFilterNode condition)
        => new(default(IFilterExpression).Within(key).Within(condition), null, 0, 2, includeTotal: false, null);

    private static async Task<IGenericResult<List<TItem>>> Read<TItem>(IGenericResult<ConfigurationPage<TItem>> page, CancellationToken cancellationToken)
    {
        if (page.IsFailure || page.Value is not { } answered) return page.ToNewResult<List<TItem>>();

        var items = await answered.Items.ToListAsync(cancellationToken).ConfigureAwait(false);
        return answered.Outcome.IsFailure ? answered.Outcome.ToNewResult<List<TItem>>() : GenericResult<List<TItem>>.Success(items);
    }
}

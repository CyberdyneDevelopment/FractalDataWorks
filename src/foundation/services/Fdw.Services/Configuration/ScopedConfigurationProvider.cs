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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<TImplementationConfiguration>> Get(string nameOrSlug, int levels, CancellationToken cancellationToken = default)
        => One(_domain.NamedOrSlugged(nameOrSlug), nameOrSlug, levels, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<TImplementationConfiguration>> Get(Guid id, int levels, CancellationToken cancellationToken = default)
        => One(_domain.Identified(id), id.ToString("D"), levels, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<ConfigurationPage<TImplementationConfiguration>>> Get(
        DomainQuery query, int levels, ConfigurationReadOptions options, CancellationToken cancellationToken = default)
        => _domain.Get(
            new DomainQuery(query.Filter.Within(_readable), query.Ordering, query.Skip, query.Take, query.IncludeTotal, query.Search), levels, options, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Create(
        TImplementationConfiguration record, string domain, string implementationName, string name, CancellationToken cancellationToken = default)
        => Make(record, domain, implementationName, name, mayReplace: false, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Save(
        TImplementationConfiguration record, string domain, string implementationName, string name, CancellationToken cancellationToken = default)
        => Make(record, domain, implementationName, name, mayReplace: true, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Update(
        TImplementationConfiguration record, string domain, string implementationName, string name, CancellationToken cancellationToken = default)
        => _domain.WriteWithin(_bounds, record, domain, implementationName, name, mayCreate: false, mayReplace: true, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Delete(Guid id, CancellationToken cancellationToken = default) => _domain.DeleteWithin(_bounds, id, cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Delete(string nameOrSlug, CancellationToken cancellationToken = default)
    {
        var page = await _domain.Get(OnlyTwo(_domain.NamedOrSlugged(nameOrSlug), _bounds.Members), cancellationToken).ConfigureAwait(false);
        var read = await Read(page, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } rows) return read.PassUp();

        return rows.Count switch
        {
            0 => Failure.From(_domain.NothingToDelete(nameOrSlug)),
            1 => await _domain.DeleteWithin(_bounds, rows[0].Id, cancellationToken).ConfigureAwait(false),
            _ => _domain.Ambiguous(nameOrSlug, [.. rows.Select(row => row.Id)]),
        };
    }

    // A member that may be new is given to the scope before the write; one that is there already is held to it by the unit.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Make(
        TImplementationConfiguration record, string domain, string implementationName, string name, bool mayReplace, CancellationToken cancellationToken)
    {
        var owned = Scope.Own(_domain, record);
        if (!owned.IsSuccess) return owned;

        using var stated = Scope.State(_domain, record);
        return await _domain.WriteWithin(_bounds, record, domain, implementationName, name, mayCreate: true, mayReplace, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<TImplementationConfiguration>> One(IFilterNode key, string asked, int levels, CancellationToken cancellationToken)
    {
        var page = await _domain.Get(OnlyTwo(key, _readable), levels, ConfigurationReadOptions.Whole, cancellationToken).ConfigureAwait(false);
        var read = await Read(page, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } found) return read.PassUp<TImplementationConfiguration>();

        return found.Count switch
        {
            0 => Result<TImplementationConfiguration>.NoValue([.. page.Messages]),
            1 => Result<TImplementationConfiguration>.Succeeded(found[0]),
            _ => _domain.Ambiguous(asked, [.. found.Select(member => member.Id)]).PassUp<TImplementationConfiguration>(),
        };
    }

    // Two are enough to know that a key is not one member's.
    private static DomainQuery OnlyTwo(IFilterNode key, IFilterNode condition)
        => new(default(IFilterExpression).Within(key).Within(condition), null, 0, 2, includeTotal: false, null);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<List<TItem>>> Read<TItem>(Result<ConfigurationPage<TItem>> page, CancellationToken cancellationToken)
    {
        if (!page.HasSucceeded(out var pageValue) || pageValue is not { } answered) return page.PassUp<List<TItem>>();

        var items = await answered.Items.ToListAsync(cancellationToken).ConfigureAwait(false);
        return !answered.Outcome.IsSuccess ? answered.Outcome.PassUp<List<TItem>>() : Result<List<TItem>>.Succeeded(items);
    }
}

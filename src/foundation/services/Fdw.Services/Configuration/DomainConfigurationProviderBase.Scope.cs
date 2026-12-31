using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Configuration.Logging;
using Fdw.Services.Results;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Configuration;

// The provider limited to a scope, and what it asks of the domain's provider (FDW-10410).
public abstract partial class DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>
    : IScopableConfigurationProvider<TImplementationConfiguration>
{
    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IScopedConfigurationProvider<TImplementationConfiguration>>> Within(ConfigurationScopeBase scope, CancellationToken cancellationToken = default)
    {
        var members = await scope.Members(this, cancellationToken).ConfigureAwait(false);
        if (!members.HasSucceeded(out var membersValue) || membersValue is not { } condition) return members.PassUp<IScopedConfigurationProvider<TImplementationConfiguration>>();

        ConfigurationScopeLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.Limited(_logger, typeof(TImplementationConfiguration).Name, scope.Name);
        return Result<IScopedConfigurationProvider<TImplementationConfiguration>>.Succeeded(
            new ScopedConfigurationProvider<TImplementationConfiguration, TDomain>(this, scope, condition));
    }

    /// <summary>The condition of the member with an id.</summary>
    /// <param name="id">The member's durable id.</param>
    /// <returns>The condition.</returns>
    internal IFilterNode Identified(Guid id) => Equal(_commands.IdColumnName, id);

    /// <summary>The condition of a member a text finds: the same members as <see cref="DomainConfigurationCommand{TDomain}.Find"/>.</summary>
    /// <param name="nameOrSlug">The name, slug or id.</param>
    /// <returns>The condition.</returns>
    internal IFilterNode NamedOrSlugged(string nameOrSlug)
    {
        List<IFilterNode> found = [Equal(_commands.NameColumnName, nameOrSlug)];
        if (DomainConfigurationCommand<TDomain>.HasSlug) found.Add(Equal(nameof(ISluggedDomainConfiguration.Slug), nameOrSlug));
        if (DomainConfigurationCommand<TDomain>.IdIn(nameOrSlug) is { } id) found.Add(Identified(id));
        return found.Count == 1 ? found[0] : new FilterGroup { Operator = LogicalOperator.Or, Nodes = found };
    }

    /// <summary>Writes a member in a unit of its own that is held to a scope.</summary>
    /// <param name="bounds">The scope.</param>
    /// <param name="record">The member.</param>
    /// <param name="domain">The domain.</param>
    /// <param name="implementationName">The implementation.</param>
    /// <param name="name">The member's name.</param>
    /// <param name="mayCreate">Whether the write may make the member.</param>
    /// <param name="mayReplace">Whether the write may change the member.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or why nothing was written.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal Task<Result> WriteWithin(
        ConfigurationUnitBounds bounds, TImplementationConfiguration record, string domain, string implementationName, string name, bool mayCreate, bool mayReplace,
        CancellationToken cancellationToken)
        => WriteInOwnUnit(record, domain, implementationName, name, mayCreate, mayReplace, bounds, cancellationToken);

    /// <summary>Deletes a member in a unit of its own that is held to a scope.</summary>
    /// <param name="bounds">The scope.</param>
    /// <param name="id">The member's durable id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or why nothing was deleted.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal Task<Result> DeleteWithin(ConfigurationUnitBounds bounds, Guid id, CancellationToken cancellationToken)
        => DeleteInOwnUnit(id, bounds, cancellationToken);

    /// <summary>The refusal of a delete that found no member.</summary>
    /// <param name="key">What was asked for.</param>
    /// <returns>The message.</returns>
    [ReturnsResultCodes(31060)]
    internal IGenericMessage NothingToDelete(string key) => DefaultConfigurationProviderLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.DeleteTargetNotFound(_logger, typeof(TImplementationConfiguration).Name, key);

    /// <summary>The refusal of a key that more than one member has.</summary>
    /// <param name="key">What was asked for.</param>
    /// <param name="ids">The members found.</param>
    /// <returns>The failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal Result Ambiguous(string key, IReadOnlyList<Guid> ids)
        => Failure.From(
            ServicesResultCodes.ByName("ConfigurationNameAmbiguous"), _logger,
            ResultDetails.Create("type", typeof(TImplementationConfiguration).Name, "name", key, "count", ids.Count)
                .With("ids", string.Join(", ", ids.Select(id => id.ToString("D", CultureInfo.InvariantCulture)))));

    // Refuses a write of a member that is not in the scope its unit is held to. Asked once the member is claimed, before any of its rows is written.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> InBounds(Guid id, ConfigurationWriteScope unit, CancellationToken ct)
    {
        if (BoundsOf(unit) is not { } bounds) return Result.Succeeded();

        var inside = await IsInside(id, bounds, unit, ct).ConfigureAwait(false);
        if (!inside.HasSucceeded(out var isInside)) return inside.PassUp();

        return isInside
            ? Result.Succeeded()
            : Failure.From(ConfigurationScopeLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.OutsideScope(_logger, typeof(TImplementationConfiguration).Name, id, bounds.Scope.Name));
    }

    // Refuses a write that left its member outside the scope its unit is held to, so the unit is rolled back.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> StaysInBounds(Guid id, string name, ConfigurationWriteScope unit, CancellationToken ct)
    {
        if (BoundsOf(unit) is not { } bounds) return Result.Succeeded();

        var inside = await IsInside(id, bounds, unit, ct).ConfigureAwait(false);
        if (!inside.HasSucceeded(out var isInside)) return inside.PassUp();

        return isInside
            ? Result.Succeeded()
            : Failure.From(ConfigurationScopeLog<DomainConfigurationProviderBase<TImplementationConfiguration, TDomain>>.LeavesScope(_logger, typeof(TImplementationConfiguration).Name, name, bounds.Scope.Name));
    }

    // Puts a member the unit made in the scope the unit is held to.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result> PutInBounds(TImplementationConfiguration record, string action, ConfigurationWriteScope unit, CancellationToken ct)
        => BoundsOf(unit) is { } bounds && string.Equals(action, MintedAction, StringComparison.Ordinal)
            ? bounds.Scope.Put(this, record, unit, ct)
            : Task.FromResult(Result.Succeeded());

    private ConfigurationUnitBounds? BoundsOf(ConfigurationWriteScope unit) => unit.Bounds is { } bounds && ReferenceEquals(bounds.Domain, this) ? bounds : null;

    // Read on the unit, so it sees what the unit wrote.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<bool>> IsInside(Guid id, ConfigurationUnitBounds bounds, ConfigurationWriteScope unit, CancellationToken ct)
    {
        var keys = KeyFields();
        if (!keys.HasSucceeded(out var keysValue) || keysValue is not { } keyFields) return keys.PassUp<bool>();

        var asked = new DomainQuery(default(IFilterExpression).Within(Identified(id)).Within(bounds.Members), null, 0, 1, includeTotal: false, null);
        var rows = await unit.Read<IEnumerable<TDomain>>(_commands.Get(DataStoreName, PathName, asked, keyFields), Target, ct).ConfigureAwait(false);
        return !rows.HasSucceeded(out var found) ? rows.PassUp<bool>() : Result<bool>.Succeeded(found?.Any() is true);
    }
}

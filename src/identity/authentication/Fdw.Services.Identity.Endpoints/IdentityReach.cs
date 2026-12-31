using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Identity.Endpoints.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Identity.Endpoints;

/// <summary>
/// The tenants whose identities the caller of an identity route reaches (FDW-9266): the one read the list, the query, the name check of a create and
/// verify all go through, so no route states a tenant term of its own.
/// </summary>
/// <remarks>
/// The reach is <see cref="IExecutionTenantScopes.ToReachRows"/>, the one every operational read has: a caller acting in a tenant reaches that tenant's identities
/// and no other tenant's; a caller acting in the global tenant reaches every tenant's but the system tenant's. An identity outside it is not found: a name read
/// answers no row, a list leaves it out, and nothing tells the caller that the name is held elsewhere.
/// </remarks>
internal sealed class IdentityReach
{
    private readonly ExecutionTenantScope _scope;
    private readonly IIdentityServiceConfigurationProvider _identities;

    private IdentityReach(ExecutionTenantScope scope, IIdentityServiceConfigurationProvider identities)
    {
        _scope = scope;
        _identities = identities;
    }

    /// <summary>Makes the reach of the current caller.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="services">The request's services.</param>
    /// <param name="logger">The logger the endpoint reports through.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The reach; the failure of the read of the reach; or a coded refusal when the caller reaches no tenant's identities.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<IdentityReach>> Of<TOwner>(IServiceProvider services, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        var reach = await services.GetRequiredService<IExecutionTenantScopes>()
            .ToReachRows(services.GetRequiredService<IAuthenticationContextAccessor>().Current, cancellationToken).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue))
            return reach.PassUp<IdentityReach>();

        return reachValue!.ReachesNothing
            ? Failure.From(IdentityEndpointLog<TOwner>.CallerReachesNoIdentity(logger))
            : Result<IdentityReach>.Succeeded(new IdentityReach(reachValue, services.GetRequiredService<IIdentityServiceConfigurationProvider>()));
    }

    /// <summary>Gets the caller's own conditions held to the tenants the caller reaches: AND-ed, so the reach can only narrow.</summary>
    /// <param name="asked">The caller's conditions, or nothing.</param>
    /// <returns>The filter, or nothing when the caller asked for nothing and reaches every tenant.</returns>
    internal IFilterExpression? Reached(IFilterExpression? asked)
    {
        List<IFilterNode> nodes = [];
        if (asked?.Root is { } given)
            nodes.Add(given);
        if (_scope.TenantTerm() is { } term)
            nodes.Add(term);

        return FilterGroup.AllOf(nodes) is { } root ? new FilterExpression { Root = root } : null;
    }

    /// <summary>Gets a query held to the tenants the caller reaches.</summary>
    /// <param name="query">The caller's query.</param>
    /// <returns>The same query with its filter held to the reach.</returns>
    internal DomainQuery Reached(DomainQuery query)
        => new(Reached(query.Filter), query.Ordering, query.Skip, query.Take, query.IncludeTotal, query.Search);

    /// <summary>Finds the identity of a name among the tenants the caller reaches.</summary>
    /// <param name="name">The identity's name.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The identity's domain row, or nothing when no identity of that name is in reach (whether it is held by a tenant outside it or by none); a failure when the read failed.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal async Task<Result<DomainConfiguration?>> Find(string name, CancellationToken cancellationToken = default)
    {
        var asked = new FilterCondition { PropertyName = nameof(DomainConfiguration.Name), Operator = FilterOperators.ByName("Equal"), Value = name };
        var page = await _identities.Get(Reached(new DomainQuery(new FilterExpression { Root = asked }, null, 0, 1, false, null)), cancellationToken).ConfigureAwait(false);
        if (!page.HasSucceeded(out var read) || read is null)
            return page.PassUp<DomainConfiguration?>();

        await foreach (var row in read.Items.WithCancellation(cancellationToken).ConfigureAwait(false))
            return Result<DomainConfiguration?>.Succeeded(row);

        return read.Outcome.IsSuccess
            ? Result<DomainConfiguration?>.NoValue()
            : read.Outcome.PassUp<DomainConfiguration?>();
    }
}

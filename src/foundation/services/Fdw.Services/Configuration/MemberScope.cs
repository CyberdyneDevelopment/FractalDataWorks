using System;
using System.Linq;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Configuration;

/// <summary>What narrows a domain's list to the members of one tenant or one organization (FDW-9999). An app's members are narrowed to with <see cref="IConfigurationAppLinks.InApp"/>.</summary>
/// <remarks>
/// Each answer is one condition of the list's own query, so the store searches, pages and counts the narrowed list. It only narrows: row security applies to the read as before, so
/// a caller who asks for a tenant or an organization whose rows they cannot see gets none.
/// </remarks>
public static class MemberScope
{
    /// <summary>The members of one tenant, without those another tenant or the platform shares with it.</summary>
    /// <param name="tenantId">The tenant.</param>
    /// <returns>The condition. The domain's container declares <c>TenantId</c>.</returns>
    public static IFilterNode OfTenant(Guid tenantId) => Equal(nameof(ITenantOwnedDomainConfiguration.TenantId), tenantId);

    /// <summary>The members that belong to one organization, of a domain whose record is an <see cref="IOrganizationOwnedDomainConfiguration"/>.</summary>
    /// <param name="organizationId">The organization.</param>
    /// <returns>The condition.</returns>
    public static IFilterNode OfOrganization(Guid organizationId) => Equal(nameof(IOrganizationOwnedDomainConfiguration.OrganizationId), organizationId);

    /// <summary>The members that meet a condition, and those the platform's own tenants share.</summary>
    /// <param name="condition">The condition.</param>
    /// <returns>The condition that takes either. The domain's container declares <c>TenantId</c>.</returns>
    public static IFilterNode OrPlatform(IFilterNode condition)
        => new FilterGroup
        {
            Operator = LogicalOperator.Or,
            Nodes =
            [
                condition,
                new FilterCondition
                {
                    PropertyName = nameof(ITenantOwnedDomainConfiguration.TenantId),
                    Operator = FilterOperators.ByName("In"),
                    Value = PlatformTenants.Shared.Cast<object?>().ToList(),
                },
            ],
        };

    /// <summary>Adds a condition to what a list's query already asks.</summary>
    /// <param name="asked">What the query asks; null when it asks nothing.</param>
    /// <param name="condition">The condition every member of the list meets as well.</param>
    /// <returns>The filter that asks for both.</returns>
    public static IFilterExpression Within(this IFilterExpression? asked, IFilterNode condition)
        => new FilterExpression
        {
            Root = asked?.Root is { } root ? new FilterGroup { Operator = LogicalOperator.And, Nodes = [root, condition] } : condition,
        };

    private static FilterCondition Equal(string property, Guid value)
        => new() { PropertyName = property, Operator = FilterOperators.ByName("Equal"), Value = value };
}

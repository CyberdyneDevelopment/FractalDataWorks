using System;
using System.Collections.Generic;
using Fdw.Claims.Abstractions;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Operations.Execution;

/// <summary>
/// Which tenants' execution items a caller reaches: for reading (<see cref="ForReading"/>) and for changing (<see cref="For"/>).
/// </summary>
/// <remarks>
/// <para>
/// The operational store has no row-level security, so the tracker gives the answers the database's tenant rule gives configuration rows, which
/// differ for reading (<c>security.fn_TenantFilter</c>) and for changing (<c>security.fn_TenantWriteFilter</c>).
/// </para>
/// <para>
/// To change, and to read for every caller but one: a system context reaches every item; a caller acting in the global tenant reaches every item;
/// a caller acting in a tenant reaches that tenant's items; anyone else reaches none. Acting in the global tenant is read from the
/// <c>globalTenant</c> claim, which is issued only on a token whose tenant is the global one and only to a member of it, the same fact
/// <c>IsPlatformAdmin</c> reads.
/// </para>
/// <para>
/// To read, a tenant run acting in the global tenant also reaches every tenant's items, except the system tenant's (FDW-7989): the tenant-run
/// branch of the read filter, which no write filter gives. A tenant run is the context the host builds for work acting as no person
/// (<see cref="TenantRunAuthenticationContext"/>): a run no person started, or the view a trigger opens for a workload whose token states no tenant.
/// The type is what is read, as the connection layer reads it (<c>TenantRun = 1</c>), never a claim; a workload's own principal gains nothing.
/// </para>
/// </remarks>
public sealed class ExecutionTenantScope
{
    private ExecutionTenantScope(bool reachesAll, Guid? tenantId, Guid? excludedTenantId)
    {
        ReachesAll = reachesAll;
        TenantId = tenantId;
        ExcludedTenantId = excludedTenantId;
    }

    /// <summary>Gets a value indicating whether the caller reaches every tenant's items, but <see cref="ExcludedTenantId"/>'s.</summary>
    public bool ReachesAll { get; }

    /// <summary>Gets the one tenant the caller reaches, when it reaches exactly one.</summary>
    public Guid? TenantId { get; }

    /// <summary>Gets the one tenant whose items a caller that reaches every tenant still does not reach; null when it reaches all of them.</summary>
    public Guid? ExcludedTenantId { get; }

    /// <summary>Gets a value indicating whether the caller reaches no item at all.</summary>
    public bool ReachesNothing => !ReachesAll && TenantId is null;

    /// <summary>
    /// Works out which tenants' items the caller may change: transition, record an event on, complete, record an item in.
    /// </summary>
    /// <param name="caller">The current authentication context, or <see langword="null"/> when there is none.</param>
    /// <returns>The tenants the caller reaches.</returns>
    public static ExecutionTenantScope For(IAuthenticationContext? caller)
    {
        if (caller is null)
            return new ExecutionTenantScope(false, null, null);

        if (caller.IsSystemContext || ActsInGlobal(caller.Claims))
            return new ExecutionTenantScope(true, null, null);

        return new ExecutionTenantScope(false, caller.ActiveTenantId, null);
    }

    /// <summary>
    /// Works out which tenants' items the caller may read: those of <see cref="For"/>, and for a tenant run acting in the global tenant every tenant's
    /// but the system tenant's.
    /// </summary>
    /// <param name="caller">The current authentication context, or <see langword="null"/> when there is none.</param>
    /// <returns>The tenants the caller reaches.</returns>
    public static ExecutionTenantScope ForReading(IAuthenticationContext? caller)
        => caller is TenantRunAuthenticationContext { IsSystemContext: false, ActiveTenantId: { } tenant } && tenant == AuthConstants.GlobalTenantId
            ? new ExecutionTenantScope(true, null, AuthConstants.SystemTenantId)
            : For(caller);

    /// <summary>
    /// Whether the caller reaches an item of the given tenant.
    /// </summary>
    /// <param name="tenantId">The tenant the item belongs to.</param>
    /// <returns><see langword="true"/> when the caller reaches it.</returns>
    public bool Reaches(Guid tenantId) => ReachesAll ? tenantId != ExcludedTenantId : TenantId == tenantId;

    /// <summary>
    /// The term a read of a store whose rows carry <c>TenantId</c> takes so it answers only the rows the caller reaches.
    /// </summary>
    /// <returns>The term, or <see langword="null"/> when the caller reaches every tenant. A caller that reaches nothing is asked nothing.</returns>
    public FilterCondition? TenantTerm()
    {
        if (!ReachesAll)
            return new FilterCondition { PropertyName = "TenantId", Operator = FilterOperators.ByName("Equal"), Value = TenantId };

        return ExcludedTenantId is { } excluded
            ? new FilterCondition { PropertyName = "TenantId", Operator = FilterOperators.ByName("NotEqual"), Value = excluded }
            : null;
    }

    private static bool ActsInGlobal(IDictionary<string, object>? claims)
        => claims is not null
           && claims.TryGetValue(ClaimDefinitions.globalTenant.Name, out var value)
           && string.Equals(value?.ToString(), "true", StringComparison.OrdinalIgnoreCase);
}

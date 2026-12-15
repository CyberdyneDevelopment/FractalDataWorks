using System;
using Fdw.Data;
using Fdw.Data.Abstractions;

namespace Fdw.Operations.Execution;

/// <summary>
/// Which tenants' rows a caller reaches: every tenant, every tenant but one, one tenant, or none. <see cref="IExecutionTenantScopes"/> makes it
/// for a caller; a store that has no row-level security applies it with <see cref="Reaches"/> and <see cref="TenantTerm"/>.
/// </summary>
public sealed class ExecutionTenantScope
{
    private ExecutionTenantScope(bool reachesAll, Guid? tenantId, Guid? excludedTenantId)
    {
        ReachesAll = reachesAll;
        TenantId = tenantId;
        ExcludedTenantId = excludedTenantId;
    }

    /// <summary>Gets the scope that reaches every tenant.</summary>
    public static ExecutionTenantScope Everything { get; } = new(true, null, null);

    /// <summary>Gets the scope that reaches no tenant.</summary>
    public static ExecutionTenantScope Nothing { get; } = new(false, null, null);

    /// <summary>Gets a value indicating whether the caller reaches every tenant's rows, but <see cref="ExcludedTenantId"/>'s.</summary>
    public bool ReachesAll { get; }

    /// <summary>Gets the one tenant the caller reaches, when it reaches exactly one.</summary>
    public Guid? TenantId { get; }

    /// <summary>Gets the one tenant whose rows a caller that reaches every tenant still does not reach; null when it reaches all of them.</summary>
    public Guid? ExcludedTenantId { get; }

    /// <summary>Gets a value indicating whether the caller reaches no row at all.</summary>
    public bool ReachesNothing => !ReachesAll && TenantId is null;

    /// <summary>Gets the scope that reaches every tenant but one.</summary>
    /// <param name="tenantId">The tenant that is not reached.</param>
    /// <returns>The scope.</returns>
    public static ExecutionTenantScope EveryBut(Guid tenantId) => new(true, null, tenantId);

    /// <summary>Gets the scope that reaches one tenant.</summary>
    /// <param name="tenantId">The tenant; null reaches nothing.</param>
    /// <returns>The scope.</returns>
    public static ExecutionTenantScope Only(Guid? tenantId) => new(false, tenantId, null);

    /// <summary>
    /// Whether the caller reaches a row of the given tenant.
    /// </summary>
    /// <param name="tenantId">The tenant the row belongs to.</param>
    /// <returns><see langword="true"/> when the caller reaches it.</returns>
    public bool Reaches(Guid tenantId) => ReachesAll ? tenantId != ExcludedTenantId : TenantId == tenantId;

    /// <summary>
    /// The term a read of a store whose rows carry <c>TenantId</c> takes so it answers only the rows the caller reaches.
    /// </summary>
    /// <returns>The term, or <see langword="null"/> when the caller reaches every tenant. A caller that reaches nothing is asked nothing:
    /// check <see cref="ReachesNothing"/> before reading.</returns>
    public FilterCondition? TenantTerm()
    {
        if (!ReachesAll)
            return new FilterCondition { PropertyName = "TenantId", Operator = FilterOperators.ByName("Equal"), Value = TenantId };

        return ExcludedTenantId is { } excluded
            ? new FilterCondition { PropertyName = "TenantId", Operator = FilterOperators.ByName("NotEqual"), Value = excluded }
            : null;
    }
}

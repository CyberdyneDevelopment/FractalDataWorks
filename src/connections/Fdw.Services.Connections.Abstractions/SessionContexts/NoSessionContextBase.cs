using System;
using Fdw.Collections;
using Fdw.Services.Authentication.Abstractions.Security;

namespace Fdw.Services.Connections.Abstractions;

/// <summary>
/// Option base for <see cref="NoSessionContextTypes"/> — the collection a connection kind declares
/// when it has no session-context concept at all.
/// </summary>
/// <remarks>
/// This base declares no <i>applying</i> behavior because there is none to declare: a kind whose
/// session contexts come from this collection never describes a calling principal to the store it
/// opens. It exists so the "no session context" position is a real, named member of a real
/// collection rather than an empty list, which would be indistinguishable from a kind that simply
/// forgot to declare its contexts.
/// </remarks>
public abstract class NoSessionContextBase : TypeOptionBase<ISessionContext>, ISessionContext
{
    /// <summary>
    /// The prefix of every partition of a kind with no session-context concept; the caller's tenant follows it.
    /// </summary>
    /// <remarks>
    /// A literal rather than an empty string so it is visible and greppable in a dumped cache key —
    /// an empty segment reads as a bug, a named one reads as the declaration it is.
    /// </remarks>
    private const string NoSessionContextPartition = "nosc";

    /// <summary>
    /// Initializes a new instance of the <see cref="NoSessionContextBase"/> class.
    /// </summary>
    /// <param name="name">The name of this session context.</param>
    protected NoSessionContextBase(string name) : base(name)
    {
    }

    /// <inheritdoc />
    /// <remarks>
    /// Non-virtual and unconditionally <see langword="true"/>: this collection has exactly one
    /// member, so it governs every authentication context by definition. That satisfies the
    /// exhaustive-and-exclusive partition the interface requires — trivially, with a partition of
    /// one.
    /// </remarks>
    public bool Governs(IAuthenticationContext? authenticationContext) => true;

    /// <inheritdoc />
    /// <remarks>
    /// Non-virtual, and the same for every caller acting in one tenant. The kind never tells its store who is calling, so the store cannot
    /// vary its answer by user and every user of a tenant may share one cached result. The tenant is part of it because a cached read
    /// is keyed by the data store's name, and a name is unique only within a tenant: two tenants may each hold a store of one name on
    /// different connections, and the one entry they would share is the first tenant's rows given to the second (FDW-9319). A caller who
    /// acts in no tenant has the partition with an empty tenant, which no tenant's partition equals.
    /// </remarks>
    public string CachePartition(IAuthenticationContext? authenticationContext)
        => string.Concat(NoSessionContextPartition, ":", authenticationContext?.ActiveTenantId?.ToString() ?? string.Empty);

    /// <inheritdoc />
    /// <remarks>
    /// Unbounded, for the same reason the partition carries no user: the kind never describes the calling
    /// principal to its store, so no per-principal rule exists to read live state and nothing about
    /// who is asking can change what comes back. Results here age like any other data — the command's
    /// own duration governs, and this imposes no security ceiling on top of it.
    /// </remarks>
    public TimeSpan MaxCacheDuration(IAuthenticationContext? authenticationContext)
        => TimeSpan.MaxValue;

    /// <inheritdoc />
    /// <remarks>
    /// Non-virtual and <see langword="true"/>: the kind never tells its store who is calling, so the store answers every caller of a
    /// tenant alike, and an empty answer is as true for the next caller as for this one.
    /// </remarks>
    public bool KeepsEmptyReads(IAuthenticationContext? authenticationContext) => true;
}

using Fdw.Services.Multitenancy.Configuration;
using Fdw.Collections;

namespace Fdw.Services.Multitenancy;

/// <summary>Base of the tenant implementations.</summary>
public abstract class TenantImplementationBase : TypeOptionBase<TenantImplementationBase>, ITenantImplementation
{
    /// <summary>Initializes a new instance of the <see cref="TenantImplementationBase"/> class.</summary>
    /// <param name="name">The name a tenant's <c>Implementation</c> holds.</param>
    /// <param name="description">What the tenant is, in one sentence.</param>
    /// <param name="isGlobal">Whether it is the home tenant, whose members may act as any tenant.</param>
    /// <param name="isSelectable">Whether a user may switch into it.</param>
    /// <param name="isPermanent">Whether a tenant of it can never be deleted.</param>
    protected TenantImplementationBase(string name, string description, bool isGlobal, bool isSelectable, bool isPermanent)
        : base(name, $"TenantImplementations:{name}", name, description, "Multitenancy")
    {
        IsGlobal = isGlobal;
        IsSelectable = isSelectable;
        IsPermanent = isPermanent;
    }

    /// <inheritdoc/>
    public bool IsGlobal { get; }

    /// <inheritdoc/>
    public bool IsSelectable { get; }

    /// <inheritdoc/>
    public bool IsPermanent { get; }

    /// <inheritdoc/>
    public abstract ITenantImplementationConfiguration NewRecord();
}

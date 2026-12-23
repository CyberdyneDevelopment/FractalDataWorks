using Fdw.Services.Multitenancy.Configuration;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Multitenancy;

/// <summary>The Global implementation: the one home tenant, whose members may act as any tenant.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(TenantImplementations), "Global")]
public sealed class GlobalTenantImplementation : TenantImplementationBase
{
    /// <summary>Initializes a new instance of the <see cref="GlobalTenantImplementation"/> class.</summary>
    public GlobalTenantImplementation()
        : base("Global", "The one home tenant, whose members may act as any tenant.", isGlobal: true, isSelectable: true, isPermanent: true)
    {
    }

    /// <inheritdoc/>
    public override ITenantImplementationConfiguration NewRecord() => new GlobalTenantConfiguration();
}

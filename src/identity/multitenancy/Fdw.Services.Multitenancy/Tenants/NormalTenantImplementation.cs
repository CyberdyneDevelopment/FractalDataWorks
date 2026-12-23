using Fdw.Services.Multitenancy.Configuration;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Multitenancy;

/// <summary>The Normal implementation: a tenant users work in.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(TenantImplementations), "Normal")]
public sealed class NormalTenantImplementation : TenantImplementationBase
{
    /// <summary>Initializes a new instance of the <see cref="NormalTenantImplementation"/> class.</summary>
    public NormalTenantImplementation()
        : base("Normal", "A tenant users work in.", isGlobal: false, isSelectable: true, isPermanent: false)
    {
    }

    /// <inheritdoc/>
    public override ITenantImplementationConfiguration NewRecord() => new NormalTenantConfiguration();
}

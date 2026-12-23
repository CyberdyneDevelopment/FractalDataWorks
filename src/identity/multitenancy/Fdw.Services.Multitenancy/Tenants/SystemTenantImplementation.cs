using Fdw.Services.Multitenancy.Configuration;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Multitenancy;

/// <summary>The System implementation: a tenant of the platform that no user switches into.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(TenantImplementations), "System")]
public sealed class SystemTenantImplementation : TenantImplementationBase
{
    /// <summary>Initializes a new instance of the <see cref="SystemTenantImplementation"/> class.</summary>
    public SystemTenantImplementation()
        : base("System", "A tenant of the platform that no user switches into.", isGlobal: false, isSelectable: false, isPermanent: true)
    {
    }

    /// <inheritdoc/>
    public override ITenantImplementationConfiguration NewRecord() => new SystemTenantConfiguration();
}

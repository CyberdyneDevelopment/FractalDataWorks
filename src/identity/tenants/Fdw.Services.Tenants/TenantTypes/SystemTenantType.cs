using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Services.Tenants.Configuration;

namespace Fdw.Services.Tenants;

/// <summary>A tenant of the platform that no user switches into.</summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(TenantTypes), "System")]
public sealed class SystemTenantType : StoredTenantType<SystemTenantConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="SystemTenantType"/> class.</summary>
    public SystemTenantType()
        : base("System", "System tenant", "A tenant of the platform that no user switches into.", "SystemTenantConfiguration", isSelectable: false, isPermanent: true)
    {
        Registration((builder, _) => RegisterRows(builder));
        Initialization((host, loggerFactory) => AttachRows(host, loggerFactory));
    }
}

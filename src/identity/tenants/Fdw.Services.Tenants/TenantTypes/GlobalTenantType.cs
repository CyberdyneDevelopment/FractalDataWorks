using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Services.Tenants.Configuration;

namespace Fdw.Services.Tenants;

/// <summary>The one home tenant, whose members may act as any tenant.</summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(TenantTypes), "Global")]
public sealed class GlobalTenantType : StoredTenantType<GlobalTenantConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="GlobalTenantType"/> class.</summary>
    public GlobalTenantType()
        : base("Global", "Global tenant", "The one home tenant, whose members may act as any tenant.", "GlobalTenantConfiguration", isSelectable: true, isPermanent: true, isGlobal: true)
    {
        Registration((builder, _) => RegisterRows(builder));
        Initialization((host, loggerFactory) => AttachRows(host, loggerFactory));
    }
}

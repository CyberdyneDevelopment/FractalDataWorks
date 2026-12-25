using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Services.Tenants.Configuration;

namespace Fdw.Services.Tenants;

/// <summary>A tenant users work in.</summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(TenantTypes), "Normal")]
public sealed class NormalTenantType : StoredTenantType<NormalTenantConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="NormalTenantType"/> class.</summary>
    public NormalTenantType()
        : base("Normal", "Tenant", "A tenant users work in.", "NormalTenantConfiguration", isSelectable: true, isPermanent: false)
    {
        Registration((builder, _) => RegisterRows(builder));
        Initialization((host, loggerFactory) => AttachRows(host, loggerFactory));
    }
}

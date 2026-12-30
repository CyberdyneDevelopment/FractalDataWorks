using Fdw.Collections.Attributes;

namespace Fdw.Services.Data;

/// <summary>
/// The platform administrator's override: <c>datastores:override-owner</c>, held by a caller acting in the global tenant. It acts for the
/// platform, so it is recorded at the Platform level.
/// </summary>
[TypeOption(typeof(DataStoreOwnerBypassTypes), "PlatformOverride")]
public sealed class PlatformOverrideDataStoreOwnerBypassType : DataStoreOwnerBypassTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="PlatformOverrideDataStoreOwnerBypassType"/> class.</summary>
    public PlatformOverrideDataStoreOwnerBypassType()
        : base("PlatformOverride", "DataStoreOwnerOverride", "WorkspaceOwnerOverrideGrant", "Platform")
    {
    }
}

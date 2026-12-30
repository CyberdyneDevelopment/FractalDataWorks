using Fdw.Collections.Attributes;

namespace Fdw.Services.Data;

/// <summary>
/// A write by a caller who is no member of the owner and whom the owner's workspace rule admits, while the setting for non-member writes is
/// <c>Record</c>. It is recorded at the Tenant level, where the tenant's administrators read it.
/// </summary>
[TypeOption(typeof(DataStoreOwnerBypassTypes), "NonMember")]
public sealed class NonMemberDataStoreOwnerBypassType : DataStoreOwnerBypassTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="NonMemberDataStoreOwnerBypassType"/> class.</summary>
    public NonMemberDataStoreOwnerBypassType()
        : base("NonMember", "DataStoreNonMemberWrite", "WorkspaceNonMemberGrant", "Tenant")
    {
    }
}

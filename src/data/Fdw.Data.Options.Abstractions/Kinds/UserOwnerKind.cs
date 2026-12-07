using Fdw.Collections.Attributes;

namespace Fdw.Data.Options;

/// <summary>A user owns the data set (FDW-8784). A data configuration rule has an organization or a workspace as owner and a custodian as its person; it is not owned by a user.</summary>
[TypeOption(typeof(DataOptionOwnerKinds), "User")]
public sealed class UserOwnerKind : DataOptionOwnerKindBase
{
    /// <summary>Initializes a new instance of the <see cref="UserOwnerKind"/> class.</summary>
    public UserOwnerKind()
        : base("User", ownsRules: false, ownsDataSets: true)
    {
    }
}

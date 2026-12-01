using Fdw.Collections.Attributes;

namespace Fdw.Services.Data;

/// <summary>The write is refused: only members of the owner and the platform administrator's override write the item.</summary>
[TypeOption(typeof(DataStoreNonMemberWrites), "Refuse")]
public sealed class RefuseDataStoreNonMemberWrite : DataStoreNonMemberWriteBase
{
    /// <summary>Initializes a new instance of the <see cref="RefuseDataStoreNonMemberWrite"/> class.</summary>
    public RefuseDataStoreNonMemberWrite()
        : base("Refuse", writes: false, records: false)
    {
    }
}

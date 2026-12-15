using Fdw.Collections.Attributes;

namespace Fdw.Services.Data;

/// <summary>The write is made and nothing records it.</summary>
[TypeOption(typeof(DataStoreNonMemberWrites), "Allow")]
public sealed class AllowDataStoreNonMemberWrite : DataStoreNonMemberWriteBase
{
    /// <summary>Initializes a new instance of the <see cref="AllowDataStoreNonMemberWrite"/> class.</summary>
    public AllowDataStoreNonMemberWrite()
        : base("Allow", writes: true, records: false)
    {
    }
}

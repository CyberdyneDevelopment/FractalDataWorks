using Fdw.Collections.Attributes;

namespace Fdw.Services.Data;

/// <summary>The write is made and recorded in the administrative audit.</summary>
[TypeOption(typeof(DataStoreNonMemberWrites), "Record")]
public sealed class RecordDataStoreNonMemberWrite : DataStoreNonMemberWriteBase
{
    /// <summary>Initializes a new instance of the <see cref="RecordDataStoreNonMemberWrite"/> class.</summary>
    public RecordDataStoreNonMemberWrite()
        : base("Record", writes: true, records: true)
    {
    }
}

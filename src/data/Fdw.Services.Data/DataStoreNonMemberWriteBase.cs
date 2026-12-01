using Fdw.Collections;

namespace Fdw.Services.Data;

/// <summary>The base of the values of the setting <c>DataStoreOwnerNonMemberWrite</c> (FDW-7990).</summary>
public abstract class DataStoreNonMemberWriteBase : TypeOptionBase<DataStoreNonMemberWriteBase>, IDataStoreNonMemberWrite
{
    /// <summary>Initializes a new instance of the <see cref="DataStoreNonMemberWriteBase"/> class.</summary>
    /// <param name="name">The value, as the setting states it.</param>
    /// <param name="writes">Whether the write may be made.</param>
    /// <param name="records">Whether a write that is made is recorded.</param>
    protected DataStoreNonMemberWriteBase(string name, bool writes, bool records)
        : base(name)
    {
        Writes = writes;
        Records = records;
    }

    /// <inheritdoc />
    public bool Writes { get; }

    /// <inheritdoc />
    public bool Records { get; }
}

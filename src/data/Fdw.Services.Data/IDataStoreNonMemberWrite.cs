using Fdw.Collections;

namespace Fdw.Services.Data;

/// <summary>One value of the setting <c>DataStoreOwnerNonMemberWrite</c> (FDW-7990).</summary>
public interface IDataStoreNonMemberWrite : ITypeOption<int, DataStoreNonMemberWriteBase>
{
    /// <summary>Gets whether the write may be made.</summary>
    bool Writes { get; }

    /// <summary>Gets whether a write that is made is recorded in the administrative audit.</summary>
    bool Records { get; }
}

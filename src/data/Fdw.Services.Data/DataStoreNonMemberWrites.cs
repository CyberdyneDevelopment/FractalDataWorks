using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Data;

/// <summary>
/// What may happen when a caller who is no member of the owner, and whom the owner's workspace rule admits, writes an owned path or container
/// (FDW-7990): the values of the setting <c>DataStoreOwnerNonMemberWrite</c>.
/// </summary>
[TypeCollection(typeof(DataStoreNonMemberWriteBase), typeof(IDataStoreNonMemberWrite), typeof(DataStoreNonMemberWrites))]
[ExcludeFromCodeCoverage]
public abstract partial class DataStoreNonMemberWrites : TypeCollectionBase<DataStoreNonMemberWriteBase, IDataStoreNonMemberWrite> { }

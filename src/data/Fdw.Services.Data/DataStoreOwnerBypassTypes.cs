using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Data;

/// <summary>What can allow a caller who is no member of an item's owner to write it, with a record (FDW-7990).</summary>
[TypeCollection(typeof(DataStoreOwnerBypassTypeBase), typeof(IDataStoreOwnerBypassType), typeof(DataStoreOwnerBypassTypes))]
[ExcludeFromCodeCoverage]
public abstract partial class DataStoreOwnerBypassTypes : TypeCollectionBase<DataStoreOwnerBypassTypeBase, IDataStoreOwnerBypassType> { }

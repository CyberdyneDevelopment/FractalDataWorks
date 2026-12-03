using System;

namespace Fdw.Services.Data;

/// <summary>An owned path or container a run writes (FDW-8482): where it is, and whose scope decides.</summary>
/// <param name="StoreId">The data store's durable Id.</param>
/// <param name="Address">The item by name; a table the path does not record keeps its name.</param>
/// <param name="Target">The path, and the container when the store records it.</param>
/// <param name="Owner">The owner whose scope decides the write.</param>
internal sealed record DataStoreRunItem(Guid StoreId, DataStoreItemAddress Address, DataStoreItemTarget Target, DataStoreItemOwner Owner);

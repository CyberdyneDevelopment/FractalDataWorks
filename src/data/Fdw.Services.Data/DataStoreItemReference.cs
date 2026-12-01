using System;

namespace Fdw.Services.Data;

/// <summary>One path, or one container of it, whose owner and the caller's rights over it are asked (FDW-8015).</summary>
/// <param name="StoreId">The data store's durable Id.</param>
/// <param name="PathId">The path's durable Id.</param>
/// <param name="ContainerId">The container's durable Id; null for the path itself.</param>
/// <param name="Address">The item by name, for messages.</param>
public sealed record DataStoreItemReference(Guid StoreId, Guid PathId, Guid? ContainerId, DataStoreItemAddress Address);

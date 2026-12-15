namespace Fdw.Services.Data;

/// <summary>How a caller was allowed to write a path or a container of a data store (FDW-7990).</summary>
/// <param name="UserId">The caller who was allowed.</param>
/// <param name="Recorded">
/// Set when the caller is no member of the owner and the write is to be recorded; null when there is nothing to record: the caller is a member,
/// the item is the store's, or the setting for non-member writes allows them without a record.
/// </param>
public sealed record DataStoreWritePermit(string UserId, DataStoreOwnerBypass? Recorded);

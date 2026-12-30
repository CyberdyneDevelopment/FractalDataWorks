namespace Fdw.Services.Data;

/// <summary>How a caller was allowed to give someone standing in a workspace that owns items of a data store (FDW-8121).</summary>
/// <param name="UserId">The caller who was allowed.</param>
/// <param name="RecordedAs">Set when the caller is no member of the workspace and the change is to be recorded; null when it is not.</param>
public sealed record DataStoreStandingPermit(string UserId, IDataStoreOwnerBypassType? RecordedAs);

namespace Fdw.Services.Data;

/// <summary>A write by someone who is no member of the item's owner, to be recorded before it is made (FDW-7990).</summary>
/// <param name="Owner">The owner the caller is no member of.</param>
/// <param name="Type">What allowed the caller, and so how the record is filed.</param>
public sealed record DataStoreOwnerBypass(DataStoreItemOwner Owner, IDataStoreOwnerBypassType Type);

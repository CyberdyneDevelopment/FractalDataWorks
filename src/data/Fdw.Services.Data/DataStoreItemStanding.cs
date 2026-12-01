namespace Fdw.Services.Data;

/// <summary>Who owns one path or container, and what the caller may do about its owner (FDW-8015).</summary>
/// <param name="Owner">The owner whose scope decides the item's writes: its own, else its path's; null when the item is the store's.</param>
/// <param name="MaySetOwner">
/// Whether the item has no owner of its own and the caller may write it now. Whether the caller may also change the workspace they then choose is
/// decided when they assign it.
/// </param>
/// <param name="MayReleaseOwner">Whether the item has an owner of its own and the caller may write it.</param>
/// <param name="OwnerChangeByOverride">
/// Whether the one of the two that is true is allowed by the platform administrator's override.
/// </param>
/// <param name="OwnerChangeRecorded">
/// Whether using the one of the two that is true is recorded in the administrative audit (FDW-8121): it is the override, or the caller is no
/// member of the owner and the setting <c>DataStoreOwnerNonMemberWrite</c> records such changes.
/// </param>
public sealed record DataStoreItemStanding(
    DataStoreItemOwner? Owner, bool MaySetOwner, bool MayReleaseOwner, bool OwnerChangeByOverride, bool OwnerChangeRecorded);

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// An answer about one path or one container of a data store: who owns it, and what the caller may do about its owner (FDW-8015).
/// </summary>
/// <remarks>Every response that answers a path or a container implements this, and one place fills it.</remarks>
public interface IDataStoreItemOwnerAnswer
{
    /// <summary>Gets or sets the workspace that owns it, by its own owner or through its path; null when it is the data store's.</summary>
    DataStoreItemOwnerResponse? Owner { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the caller may give it an owner: it has none of its own and the caller may write it. Whether the
    /// caller may also change the workspace they choose is decided when they assign it.
    /// </summary>
    bool MaySetOwner { get; set; }

    /// <summary>Gets or sets a value indicating whether the caller may release its owner: it has one of its own and the caller may write it.</summary>
    bool MayReleaseOwner { get; set; }

    /// <summary>Gets or sets a value indicating whether the one of those two that is true is a platform administrator's override.</summary>
    bool OwnerChangeByOverride { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether using the one of those two that is true is recorded in the administrative audit (FDW-8121): the
    /// override, or a change by someone who is no member of the owner while the setting for such changes records them.
    /// </summary>
    bool OwnerChangeRecorded { get; set; }
}

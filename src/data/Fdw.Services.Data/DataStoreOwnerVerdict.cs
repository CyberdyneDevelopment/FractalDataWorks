namespace Fdw.Services.Data;

/// <summary>The answer of the decision about one owner (FDW-8121).</summary>
/// <param name="RecordedAs">What allowed a non-member whose change is recorded; null when nothing is recorded.</param>
/// <param name="Setting">The value of the non-member setting that answered; null for a member and for the platform override.</param>
internal sealed record DataStoreOwnerVerdict(IDataStoreOwnerBypassType? RecordedAs, IDataStoreNonMemberWrite? Setting)
{
    /// <summary>Gets whether the change is refused.</summary>
    internal bool Refused => Setting is { Writes: false };
}

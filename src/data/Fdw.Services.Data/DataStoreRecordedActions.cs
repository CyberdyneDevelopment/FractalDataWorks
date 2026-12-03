namespace Fdw.Services.Data;

/// <summary>
/// What was done, as the end of a recorded write's change kind in the administrative audit (FDW-7990). The beginning is the
/// <see cref="IDataStoreOwnerBypassType.ChangeKindPrefix"/> of what allowed the write.
/// </summary>
internal static class DataStoreRecordedActions
{
    /// <summary>A path or a container was added under an owned path.</summary>
    internal const string Add = "Add";

    /// <summary>An owned path or container was changed.</summary>
    internal const string Change = "Change";

    /// <summary>An owned path or container was removed.</summary>
    internal const string Delete = "Delete";

    /// <summary>A container under an owned path was given an owner of its own.</summary>
    internal const string Assign = "Assign";

    /// <summary>A path or a container was given back to its store.</summary>
    internal const string Release = "Release";

    /// <summary>A pipeline run was admitted to write a path or a container (FDW-8482).</summary>
    internal const string Run = "Run";

    /// <summary>Follows a kind in the second entry recorded when the write the first one was kept for failed.</summary>
    internal const string FailedSuffix = "Failed";

    /// <summary>Why the second entry was recorded.</summary>
    internal const string FailedReason = "The write this entry was recorded for reported a failure.";
}

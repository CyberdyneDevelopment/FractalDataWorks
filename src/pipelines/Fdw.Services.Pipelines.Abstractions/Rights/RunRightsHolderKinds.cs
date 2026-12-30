namespace Fdw.Services.Pipelines.Abstractions.Rights;

/// <summary>The kinds of holder a save is judged against.</summary>
public static class RunRightsHolderKinds
{
    /// <summary>A schedule.</summary>
    public const string Schedule = "Schedule";

    /// <summary>A webhook trigger.</summary>
    public const string Webhook = "Webhook";
}

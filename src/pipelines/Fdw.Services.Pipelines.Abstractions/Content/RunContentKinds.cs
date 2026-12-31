namespace Fdw.Services.Pipelines.Abstractions.Content;

/// <summary>The kinds of content a run carries a fingerprint of.</summary>
public static class RunContentKinds
{
    /// <summary>A pipeline.</summary>
    public const string Pipeline = "Pipeline";

    /// <summary>A transformation.</summary>
    public const string Transformation = "Transformation";
}

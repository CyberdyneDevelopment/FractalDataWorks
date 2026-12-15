namespace Fdw.Services.Workspaces;

/// <summary>What an upload has written to the document record layer so far (FDW-8981), so a failed one is undone for exactly what it wrote.</summary>
internal sealed class UploadProgress
{
    /// <summary>Gets or sets whether the document's record was saved.</summary>
    public bool RecordSaved { get; set; }
}

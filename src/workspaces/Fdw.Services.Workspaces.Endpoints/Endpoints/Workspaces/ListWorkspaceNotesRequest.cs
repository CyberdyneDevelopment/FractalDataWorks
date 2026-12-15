using System;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>What a caller supplies to read a workspace's discussion, and the filters that narrow it (FDW-8978).</summary>
/// <remarks>Each filter is optional; one that is not sent narrows nothing. A filter that is sent and is not a valid value is refused rather than ignored.</remarks>
public class ListWorkspaceNotesRequest
{
    /// <summary>Gets or sets the workspace, from the route.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the subject kind the notes are about.</summary>
    public string? SubjectKind { get; set; }

    /// <summary>Gets or sets the subject the notes are about.</summary>
    public Guid? SubjectId { get; set; }

    /// <summary>Gets or sets the note kind: a <c>WorkspaceNoteKinds</c> name.</summary>
    public string? Kind { get; set; }

    /// <summary>Gets or sets whether the notes are answered (true) or still open (false).</summary>
    public bool? Answered { get; set; }
}

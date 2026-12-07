using System;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Marks a question answered, or opens it again (FDW-8978).</summary>
public class AnswerWorkspaceNoteRequest
{
    /// <summary>Gets or sets the workspace, from the route.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the note, from the route.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets whether the question is answered. Required: true marks it answered and false opens it again.</summary>
    public bool? Answered { get; set; }
}

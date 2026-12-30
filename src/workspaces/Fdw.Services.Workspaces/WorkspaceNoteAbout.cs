namespace Fdw.Services.Workspaces;

/// <summary>A note about a subject and the workspace it was raised in (FDW-8984).</summary>
/// <param name="Note">The note.</param>
/// <param name="WorkspaceName">The name of the workspace the note was raised in.</param>
public sealed record WorkspaceNoteAbout(INoteImplementationConfiguration Note, string WorkspaceName);

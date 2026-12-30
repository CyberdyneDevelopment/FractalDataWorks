using Fdw.Collections;

namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>A kind of note in a workspace's discussion: what the note is for (FDW-8978).</summary>
public interface IWorkspaceNoteKind : ITypeOption<int, WorkspaceNoteKindBase>
{
    /// <summary>Gets a value indicating whether a note of this kind is a question that can be marked answered.</summary>
    bool CanBeAnswered { get; }

    /// <summary>Gets a value indicating whether a note of this kind answers another note and so names the note it answers as its parent.</summary>
    bool NeedsParent { get; }
}

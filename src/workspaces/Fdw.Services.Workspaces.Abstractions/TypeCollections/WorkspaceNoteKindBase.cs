using Fdw.Collections;

namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>Base for the kinds of note in a workspace's discussion (FDW-8978).</summary>
/// <remarks>
/// No id is passed: <see cref="TypeOptionBase{TBase}"/> derives one from the option's fully qualified type name. Nothing persists that id;
/// <c>workspace.NoteConfiguration.NoteKind</c> holds the option's name, so the name is the part of this contract that must not change once rows exist.
/// </remarks>
public abstract class WorkspaceNoteKindBase : TypeOptionBase<WorkspaceNoteKindBase>, IWorkspaceNoteKind
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceNoteKindBase"/> class.</summary>
    /// <remarks>Used only by the source generator's Empty sentinel; a real option always supplies its parameters.</remarks>
    protected WorkspaceNoteKindBase()
        : this(string.Empty, false, false)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="WorkspaceNoteKindBase"/> class.</summary>
    /// <param name="name">The kind name, stored in <c>workspace.NoteConfiguration.NoteKind</c>.</param>
    /// <param name="canBeAnswered">Whether a note of this kind is a question that can be marked answered.</param>
    /// <param name="needsParent">Whether a note of this kind answers another note and so names it as its parent.</param>
    protected WorkspaceNoteKindBase(string name, bool canBeAnswered, bool needsParent)
        : base(name)
    {
        CanBeAnswered = canBeAnswered;
        NeedsParent = needsParent;
    }

    /// <inheritdoc />
    public bool CanBeAnswered { get; }

    /// <inheritdoc />
    public bool NeedsParent { get; }
}

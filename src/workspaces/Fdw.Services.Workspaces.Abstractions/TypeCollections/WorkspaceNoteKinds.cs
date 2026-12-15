using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>The kinds of note in a workspace's discussion: a comment, a question and a reply (FDW-8978).</summary>
/// <remarks>
/// Extensible by design: <c>workspace.NoteConfiguration.NoteKind</c> carries no CHECK over the names, and its CHECKs bind only what a name cannot
/// (a reply is never answered). No code switches on a kind's name; each states what it is through <see cref="IWorkspaceNoteKind"/>.
/// </remarks>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(WorkspaceNoteKindBase), typeof(IWorkspaceNoteKind), typeof(WorkspaceNoteKinds))]
public abstract partial class WorkspaceNoteKinds : TypeCollectionBase<WorkspaceNoteKindBase, IWorkspaceNoteKind>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}

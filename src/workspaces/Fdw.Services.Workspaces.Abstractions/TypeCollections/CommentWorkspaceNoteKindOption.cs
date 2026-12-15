using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>A comment about a subject; it is neither answered nor a reply.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WorkspaceNoteKinds), "Comment")]
public sealed class CommentWorkspaceNoteKindOption : WorkspaceNoteKindBase
{
    /// <summary>Initializes a new instance of the <see cref="CommentWorkspaceNoteKindOption"/> class.</summary>
    public CommentWorkspaceNoteKindOption() : base("Comment", canBeAnswered: false, needsParent: false)
    {
    }
}

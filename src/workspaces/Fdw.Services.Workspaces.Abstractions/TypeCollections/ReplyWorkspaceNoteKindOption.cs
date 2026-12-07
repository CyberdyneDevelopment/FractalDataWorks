using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>A reply to another note of the same workspace and subject; it names that note as its parent and is never marked answered itself.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WorkspaceNoteKinds), "Reply")]
public sealed class ReplyWorkspaceNoteKindOption : WorkspaceNoteKindBase
{
    /// <summary>Initializes a new instance of the <see cref="ReplyWorkspaceNoteKindOption"/> class.</summary>
    public ReplyWorkspaceNoteKindOption() : base("Reply", canBeAnswered: false, needsParent: true)
    {
    }
}

using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>A question about a subject; it stays open until it is marked answered.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WorkspaceNoteKinds), "Question")]
public sealed class QuestionWorkspaceNoteKindOption : WorkspaceNoteKindBase
{
    /// <summary>Initializes a new instance of the <see cref="QuestionWorkspaceNoteKindOption"/> class.</summary>
    public QuestionWorkspaceNoteKindOption() : base("Question", canBeAnswered: true, needsParent: false)
    {
    }
}

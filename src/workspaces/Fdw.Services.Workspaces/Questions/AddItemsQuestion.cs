using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>Whether the caller may put an item of a type in the workspace.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WorkspaceItemQuestions), "Add")]
public sealed class AddItemsQuestion : WorkspaceItemQuestionBase
{
    /// <summary>Initializes a new instance of the <see cref="AddItemsQuestion"/> class.</summary>
    public AddItemsQuestion()
        : base("Add", "the caller neither owns it, holds a membership that may add them, nor holds workspaces:write")
    {
    }

    /// <inheritdoc />
    public override bool Grants(WorkspaceItemRights rights) => rights.MayAdd;

    /// <inheritdoc />
    /// <remarks>404 when the caller may not view the workspace; 403 once they may.</remarks>
    public override string RefusalCode(bool views) => views ? "WorkspaceWriteNotPermitted" : "WorkspaceNotVisible";
}

using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>Whether the caller may change an item of a type in the workspace, or take one out of it.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WorkspaceItemQuestions), "Manage")]
public sealed class ManageItemsQuestion : WorkspaceItemQuestionBase
{
    /// <summary>Initializes a new instance of the <see cref="ManageItemsQuestion"/> class.</summary>
    public ManageItemsQuestion()
        : base("Manage", "the caller neither owns it, holds a membership that may change them, nor holds workspaces:write")
    {
    }

    /// <inheritdoc />
    public override bool Grants(WorkspaceItemRights rights) => rights.MayManage;

    /// <inheritdoc />
    /// <remarks>404 when the caller may not view the workspace; 403 once they may.</remarks>
    public override string RefusalCode(bool views) => views ? "WorkspaceWriteNotPermitted" : "WorkspaceNotVisible";
}

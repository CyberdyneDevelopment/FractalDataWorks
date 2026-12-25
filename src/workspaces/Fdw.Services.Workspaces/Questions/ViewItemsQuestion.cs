using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>Whether the caller sees which items of a type the workspace holds.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WorkspaceItemQuestions), "View")]
public sealed class ViewItemsQuestion : WorkspaceItemQuestionBase
{
    /// <summary>Initializes a new instance of the <see cref="ViewItemsQuestion"/> class.</summary>
    public ViewItemsQuestion()
        : base("View", "the caller neither owns it, holds a role that lists them, nor may see them by a permission or because it is open")
    {
    }

    /// <inheritdoc />
    public override bool Grants(WorkspaceItemRights rights) => rights.MayView;

    /// <inheritdoc />
    /// <remarks>404 when the caller may not view the workspace; 403 once they may.</remarks>
    public override string RefusalCode(bool views) => views ? "WorkspaceItemsNotVisible" : "WorkspaceNotVisible";
}

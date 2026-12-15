using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;

namespace Fdw.Services.Workspaces;

/// <summary>The main workspace: where finished things live, and the one a promotion is made into (FDW-9443).</summary>
/// <remarks>What a workspace was before it had a type: it holds no development work and accepts promotions. Its rows live in <c>workspace.DataWorkspaceConfiguration</c>.</remarks>
[ExcludeFromCodeCoverage]
[Implementation(typeof(WorkspaceTypes), "DataWorkspace")]
public sealed class DataWorkspaceType : WorkspaceType<DataWorkspaceConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DataWorkspaceType"/> class.</summary>
    public DataWorkspaceType()
        : base(
            name: "DataWorkspace",
            displayName: "Data Workspace",
            description: "The main workspace: where finished data work lives, and the workspace a promotion is made into",
            defaultContainerName: "DataWorkspaceConfiguration",
            holdsDevelopmentWork: false,
            acceptsPromotions: true)
    {
    }
}

using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;

namespace Fdw.Services.Workspaces;

/// <summary>A workspace where data work is developed before it is finished: what is promoted comes from here, and nothing is promoted into it (FDW-9443).</summary>
/// <remarks>It holds development work and accepts no promotions. Its rows live in <c>workspace.DataDevelopmentWorkspaceConfiguration</c>.</remarks>
[ExcludeFromCodeCoverage]
[Implementation(typeof(WorkspaceTypes), "DataDevelopmentWorkspace")]
public sealed class DataDevelopmentWorkspaceType : WorkspaceType<DataDevelopmentWorkspaceConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="DataDevelopmentWorkspaceType"/> class.</summary>
    public DataDevelopmentWorkspaceType()
        : base(
            name: "DataDevelopmentWorkspace",
            displayName: "Data Development Workspace",
            description: "A workspace where data work is developed before it is finished; what is promoted comes from here",
            defaultContainerName: "DataDevelopmentWorkspaceConfiguration",
            holdsDevelopmentWork: true,
            acceptsPromotions: false)
    {
    }
}

using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Pipelines;

/// <summary>
/// A pipeline attached to a workspace.
/// </summary>
/// <remarks>
/// Declared here rather than in the workspaces package because this package owns the pipeline.
/// A host that has not referenced pipelines cannot attach one to a workspace.
/// </remarks>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WorkspaceItemTypes), "Pipeline")]
public sealed class PipelineItemType : WorkspaceItemTypeBase
{
    /// <summary>The kind's name.</summary>
    public const string KindName = "Pipeline";

    /// <summary>Initializes a new instance of the <see cref="PipelineItemType"/> class.</summary>
    /// <remarks>
    /// Why <c>canBeOwned: true</c>: a pipeline is a component of the project that built it, in the
    /// same sense as a sketched data set — it exists to move that project's data and has no life
    /// once the project is archived.
    /// </remarks>
    public PipelineItemType()
        : base(KindName, canBeOwned: true, releasedOnArchive: false, releaseIsDecided: false, canBePromoted: false, WorkspaceItemListing.Linked)
    {
    }
}

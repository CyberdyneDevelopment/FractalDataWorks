using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Data.DataSets;

/// <summary>
/// A data set attached to a workspace.
/// </summary>
/// <remarks>
/// Declared here rather than in the workspaces package because this package owns the data set. A
/// host that has not referenced data sets cannot attach one to a workspace, and the resource-kind
/// collection is therefore an accurate description of what that host can actually do.
/// </remarks>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WorkspaceItemTypes), "DataSet")]
public sealed class DataSetItemType : WorkspaceItemTypeBase
{
    /// <summary>The kind's name, stated once: the option and the label source of a note about a data set (FDW-8978) both use it, so the two cannot disagree by a typo.</summary>
    public const string KindName = "DataSet";

    /// <summary>Initializes a new instance of the <see cref="DataSetItemType"/> class.</summary>
    public DataSetItemType()
        : base(KindName, canBeOwned: true, releasedOnArchive: false, releaseIsDecided: false, canBePromoted: true, WorkspaceItemListing.Linked)
    {
    }
}

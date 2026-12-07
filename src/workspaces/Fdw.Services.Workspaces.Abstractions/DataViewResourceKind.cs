using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>
/// A data view attached to a workspace.
/// </summary>
/// <remarks>
/// Declared here because the workspaces domain owns the data view type itself.
/// </remarks>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WorkspaceResourceKinds), "DataView")]
public sealed class DataViewResourceKind : WorkspaceResourceKindBase
{
    /// <summary>The kind's name, which <c>workspace.WorkspaceResource.ResourceType</c> stores.</summary>
    public const string KindName = "DataView";

    /// <summary>Initializes a new instance of the <see cref="DataViewResourceKind"/> class.</summary>
    public DataViewResourceKind()
        : base(KindName, canBeOwned: true, releasedOnArchive: false, releaseIsDecided: false, canBePromoted: false)
    {
    }
}

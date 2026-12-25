using Fdw.Collections.Attributes;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>An item type of another package: its items name their workspace on their own rows and only the workspace's members reach them.</summary>
[TypeOption(typeof(WorkspaceItemTypes), TypeName)]
public sealed class TestMembersOnlyWorkspaceItemType : WorkspaceItemTypeBase
{
    /// <summary>The type's name.</summary>
    public const string TypeName = "TestPrivateNote";

    /// <summary>Initializes a new instance of the <see cref="TestMembersOnlyWorkspaceItemType"/> class.</summary>
    public TestMembersOnlyWorkspaceItemType()
        : base(TypeName, canBeOwned: false, releasedOnArchive: false, releaseIsDecided: false, canBePromoted: false, WorkspaceItemListing.FromSource, isForMembersOnly: true)
    {
    }
}

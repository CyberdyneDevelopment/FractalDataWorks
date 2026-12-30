using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// A workspace resource kind that states it cannot be owned (FDW-8980), which DataStoreOwnership.feature places, re-owns and attaches as owned to see each refused.
/// No shipped kind states it since the data store kind stopped.
/// </summary>
[TypeOption(typeof(WorkspaceItemTypes), "TestUnowned")]
[ExcludeFromCodeCoverage]
public sealed class TestUnownedWorkspaceItemType : WorkspaceItemTypeBase
{
    /// <summary>Initializes a new instance of the <see cref="TestUnownedWorkspaceItemType"/> class.</summary>
    public TestUnownedWorkspaceItemType()
        : base("TestUnowned", canBeOwned: false, releasedOnArchive: false, releaseIsDecided: false, canBePromoted: false, WorkspaceItemListing.Linked)
    {
    }
}

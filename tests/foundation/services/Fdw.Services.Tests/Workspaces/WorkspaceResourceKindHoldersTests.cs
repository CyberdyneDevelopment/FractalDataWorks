using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Services.Data;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// FDW-8740: a workspace resource kind says how its links are found when a thing of it goes: no holder (a member of its own domain) or a holder that is a registered kind other
/// than itself and the only kind of that holder to state the held type. A kind that cannot say is refused at Initialize, so no delete skips it in silence.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "Workspaces")]
public sealed class WorkspaceResourceKindHoldersTests
{
    [Fact]
    public void EveryRegisteredKindSaysHowItsLinksAreFound()
    {
        IReadOnlyList<IWorkspaceResourceKind> registered = [.. WorkspaceResourceKinds.All()];

        WorkspaceResourceKindHolders.Check(registered, NullLogger.Instance).IsSuccess.ShouldBeTrue();
        registered.Where(kind => kind.HeldBy is not null).Select(kind => kind.Name)
            .ShouldBe([DataPathResourceKind.KindName, DataContainerResourceKind.KindName], ignoreOrder: true);
        registered.Where(kind => kind.HeldBy is not null).Select(kind => kind.HeldBy?.KindName).ShouldAllBe(holder => holder == DataStoreResourceKind.KindName);
    }

    [Fact]
    public void AKindHeldByAKindNothingRegisteredIsRefused()
    {
        var result = WorkspaceResourceKindHolders.Check([new Held("Child", "Nothing", typeof(Guid))], NullLogger.Instance);

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeOfType<WorkspaceResourceKindHolderInvalidCode>();
        var message = result.CurrentMessage.ShouldNotBeNull();
        message.ShouldContain("'Child' is held by 'Nothing'");
        message.ShouldContain("no registered kind has that name");
    }

    [Fact]
    public void AKindThatHoldsItselfIsRefused()
    {
        var result = WorkspaceResourceKindHolders.Check([new Held("Child", "Child", typeof(Guid))], NullLogger.Instance);

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeOfType<WorkspaceResourceKindHolderInvalidCode>();
        var message = result.CurrentMessage.ShouldNotBeNull();
        message.ShouldContain("'Child' is held by 'Child'");
        message.ShouldContain("a kind cannot hold itself");
    }

    [Fact]
    public void TwoKindsOfOneHolderThatStateOneHeldTypeAreRefused()
    {
        var result = WorkspaceResourceKindHolders.Check(
            [new Held("Holder", null, typeof(Guid)), new Held("First", "Holder", typeof(string)), new Held("Second", "Holder", typeof(string))], NullLogger.Instance);

        result.IsFailure.ShouldBeTrue();
        result.Code.ShouldBeOfType<WorkspaceResourceKindHolderInvalidCode>();
        var message = result.CurrentMessage.ShouldNotBeNull();
        message.ShouldContain("'First' is held by 'Holder'");
        message.ShouldContain("another kind of the same holder states the same held type");
    }

    [Fact]
    public void KindsHeldByARegisteredKindEachWithItsOwnTypeAreAccepted()
    {
        WorkspaceResourceKindHolders.Check(
            [new Held("Holder", null, typeof(Guid)), new Held("First", "Holder", typeof(string)), new Held("Second", "Holder", typeof(int))], NullLogger.Instance)
            .IsSuccess.ShouldBeTrue();
    }

    private sealed class Held : WorkspaceResourceKindBase
    {
        public Held(string name, string? holder, Type heldType)
            : base(
                name, canBeOwned: true, releasedOnArchive: false, releaseIsDecided: false, canBePromoted: false,
                heldBy: holder is null ? null : new WorkspaceLinkHolder(holder, heldType))
        {
        }
    }
}

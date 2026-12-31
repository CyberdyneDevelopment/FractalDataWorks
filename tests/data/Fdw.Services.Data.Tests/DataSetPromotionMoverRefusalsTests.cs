using System;
using System.Linq;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Promotions;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Promotions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-8982: what the data set mover refuses of its own move, read from the data set's stored owner and the caller's permissions without a data set provider. The data set must be
/// stored as owned by the source workspace (PromotionOwnerNotReconciled, never fixed silently) and its record must hold an owner at all, and the caller must hold the update permission of
/// that data set (DataSetUpdateNotPermitted).
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "Workspaces")]
public sealed class DataSetPromotionMoverRefusalsTests
{
    private static readonly Guid DataSetId = Guid.Parse("00000000-0000-0000-0000-0000000000d1");
    private static readonly Guid SourceId = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid TargetId = Guid.Parse("00000000-0000-0000-0000-0000000000a2");

    private static readonly PromotionMoveRequest Request = new(
        new WorkspaceConfiguration { Id = SourceId, Name = "Sandbox" }, new WorkspaceConfiguration { Id = TargetId, Name = "Production" }, DataSetId);

    private static SimpleDataSetConfiguration DataSetOwnedBy(string ownerKind, Guid ownerId)
    {
        var dataSet = new SimpleDataSetConfiguration { Id = DataSetId, Name = "Orders" };
        DataSetOwners.Set(dataSet, new DataSetOwner(ownerKind, ownerId));
        return dataSet;
    }

    private static IAuthenticationContextAccessor CallerWith(params string[] permissions)
    {
        var context = new Mock<IAuthenticationContext>();
        context.SetupGet(c => c.Permissions).Returns(permissions);
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(context.Object);
        return accessor.Object;
    }

    private static string WriteOf(Guid dataSetId) => $"datasets/{dataSetId:D}:write";

    private static string CodeOf(string name) => WorkspacesResultCodes.ByName(name).Code;

    private static string[] CodesOf(System.Collections.Generic.IEnumerable<Result> refusals) => [.. refusals.SelectMany(refusal => refusal.Messages).Select(message => message.Code).OfType<string>()];

    [Fact]
    public void ADataSetStoredAsOwnedBySourceWhoseUpdateTheCallerMayDoMakesNoRefusal()
    {
        var refusals = DataSetPromotionMover.Refusals(DataSetOwnedBy("Workspace", SourceId), Request, CallerWith(WriteOf(DataSetId)), NullLogger<DataSetPromotionMover>.Instance);

        refusals.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("datasets:write")]
    [InlineData("datasets:*")]
    [InlineData("*:*")]
    public void ACallerHoldingTheTenantWideWriteTheUpdateRouteAsksMakesNoRefusal(string held)
    {
        var refusals = DataSetPromotionMover.Refusals(DataSetOwnedBy("Workspace", SourceId), Request, CallerWith(held), NullLogger<DataSetPromotionMover>.Instance);

        refusals.ShouldBeEmpty();
    }

    [Fact]
    public void ACallerHoldingOnlyTheUpdateActionIsRefusedBecauseTheUpdateRouteAsksWrite()
    {
        var refusals = DataSetPromotionMover.Refusals(DataSetOwnedBy("Workspace", SourceId), Request, CallerWith("datasets:update", $"datasets/{DataSetId:D}:update"), NullLogger<DataSetPromotionMover>.Instance);

        CodesOf(refusals).ShouldBe(new[] { CodeOf("DataSetUpdateNotPermitted") });
    }

    [Theory]
    [InlineData("User")]
    [InlineData("Organization")]
    public void ADataSetStoredAsOwnedByAUserOrAnOrganizationIsRefusedOwnerNotReconciled(string ownerKind)
    {
        var refusals = DataSetPromotionMover.Refusals(DataSetOwnedBy(ownerKind, SourceId), Request, CallerWith(WriteOf(DataSetId)), NullLogger<DataSetPromotionMover>.Instance);

        CodesOf(refusals).ShouldBe(new[] { CodeOf("PromotionOwnerNotReconciled") });
    }

    [Fact]
    public void ADataSetStoredAsOwnedByAnotherWorkspaceIsRefusedOwnerNotReconciled()
    {
        var refusals = DataSetPromotionMover.Refusals(DataSetOwnedBy("Workspace", Guid.NewGuid()), Request, CallerWith(WriteOf(DataSetId)), NullLogger<DataSetPromotionMover>.Instance);

        CodesOf(refusals).ShouldBe(new[] { CodeOf("PromotionOwnerNotReconciled") });
    }

    [Fact]
    public void ACallerWithoutTheUpdatePermissionOfTheDataSetIsRefusedDataSetUpdateNotPermitted()
    {
        var refusals = DataSetPromotionMover.Refusals(DataSetOwnedBy("Workspace", SourceId), Request, CallerWith(WriteOf(Guid.NewGuid())), NullLogger<DataSetPromotionMover>.Instance);

        CodesOf(refusals).ShouldBe(new[] { CodeOf("DataSetUpdateNotPermitted") });
    }

    [Fact]
    public void ACallerWithNoAuthenticationContextIsRefusedDataSetUpdateNotPermitted()
    {
        var accessor = new Mock<IAuthenticationContextAccessor>();

        var refusals = DataSetPromotionMover.Refusals(DataSetOwnedBy("Workspace", SourceId), Request, accessor.Object, NullLogger<DataSetPromotionMover>.Instance);

        CodesOf(refusals).ShouldBe(new[] { CodeOf("DataSetUpdateNotPermitted") });
    }

    [Fact]
    public void ADataSetNotStoredAsOwnedByTheSourceAndANotPermittedCallerAreBothRefused()
    {
        var refusals = DataSetPromotionMover.Refusals(DataSetOwnedBy("Workspace", Guid.NewGuid()), Request, CallerWith(), NullLogger<DataSetPromotionMover>.Instance);

        CodesOf(refusals).ShouldBe(new[] { CodeOf("PromotionOwnerNotReconciled"), CodeOf("DataSetUpdateNotPermitted") });
    }

    [Fact]
    public void ADataSetWhoseRecordHoldsNoOwnerIsRefusedAndTheRefusalNamesIt()
    {
        var record = new Mock<IDataSetImplementationConfiguration>();
        record.SetupGet(d => d.Id).Returns(DataSetId);
        record.SetupGet(d => d.Name).Returns("Orders");
        record.SetupGet(d => d.Implementation).Returns("Simple");

        var refusals = DataSetPromotionMover.Refusals(record.Object, Request, CallerWith(WriteOf(DataSetId)), NullLogger<DataSetPromotionMover>.Instance);

        refusals.ShouldHaveSingleItem().IsFailure.ShouldBeTrue();
        refusals[0].Messages.ShouldHaveSingleItem().Message.ShouldContain("Orders");
    }
}

using System;
using System.Linq;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Endpoints;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// FDW-9443: a workspace is of one type, DataWorkspace or DataDevelopmentWorkspace, stated when it is made and never changed; a row whose implementation is no
/// registered type is refused where it is read, never read as another type. Each test makes the real call the endpoints make.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class WorkspaceTypeTests
{
    private static readonly Guid OrganizationId = Guid.Parse("00000000-0000-0000-0000-0000000000e1");
    private static readonly WorkspaceOwnership Ownership = new(Guid.Parse("00000000-0000-0000-0000-0000000000f1"), null);

    private static DataWorkspaceConfiguration Workspace(string? implementation) => new()
    {
        Id = Guid.NewGuid(),
        Name = "Quakes",
        Implementation = implementation!,
        OrganizationId = OrganizationId,
    };

    [Fact]
    public void TheCollectionHoldsTheTwoTypesEachInItsOwnTable()
    {
        WorkspaceTypes.All().Values.Select(type => type.Name).OrderBy(name => name, StringComparer.Ordinal)
            .ShouldBe(["DataDevelopmentWorkspace", "DataWorkspace"]);
        WorkspaceTypes.DataWorkspace.Container.ShouldBe("DataWorkspaceConfiguration");
        WorkspaceTypes.DataDevelopmentWorkspace.Container.ShouldBe("DataDevelopmentWorkspaceConfiguration");
    }

    [Fact]
    public void EachTypeMakesTheRecordOfItsOwnKind()
    {
        WorkspaceTypes.DataWorkspace.NewConfiguration().ShouldBeOfType<DataWorkspaceConfiguration>();
        WorkspaceTypes.DataDevelopmentWorkspace.NewConfiguration().ShouldBeOfType<DataDevelopmentWorkspaceConfiguration>();
    }

    [Theory]
    [InlineData("DataDevelopmentWorkspace")]
    [InlineData("DataWorkspace")]
    public void ACreateThatStatesARegisteredImplementationIsRight(string implementation)
    {
        WorkspaceLifecycleValidator.ValidateImplementation("Quakes", implementation, NullLogger.Instance).IsSuccess.ShouldBeTrue();
        WorkspaceLifecycleValidator.ValidateImplementationRequired("Quakes", implementation, NullLogger.Instance).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void ACreateThatStatesNoImplementationIsRefusedAsNotStated(string? implementation)
        => WorkspaceLifecycleValidator.ValidateImplementationRequired("Quakes", implementation, NullLogger.Instance).Code.ShouldBeOfType<WorkspaceImplementationNotStatedCode>();

    [Theory]
    [InlineData("Sandbox")]
    [InlineData("Permanent")]
    [InlineData("Workspace")]
    public void ACreateThatStatesAnImplementationThatIsNoTypeIsRefusedAsUnknownNamingIt(string implementation)
    {
        var refused = WorkspaceLifecycleValidator.ValidateImplementationRequired("Quakes", implementation, NullLogger.Instance);

        refused.Code.ShouldBeOfType<WorkspaceImplementationUnknownCode>();
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain(implementation);
    }

    [Fact]
    public void AnUpdateOrAListThatLeavesTheImplementationOutIsNotRefused()
        => WorkspaceLifecycleValidator.ValidateImplementation("Quakes", null, NullLogger.Instance).IsSuccess.ShouldBeTrue();

    [Fact]
    public void AnUpdateThatLeavesTheImplementationOutKeepsIt()
        => WorkspaceLifecycleValidator.ValidateImplementationUnchanged("Quakes", null, WorkspaceTypes.DataDevelopmentWorkspace, NullLogger.Instance).IsSuccess.ShouldBeTrue();

    [Fact]
    public void AnUpdateThatStatesTheImplementationTheWorkspaceHasChangesNothing()
        => WorkspaceLifecycleValidator.ValidateImplementationUnchanged("Quakes", "DataDevelopmentWorkspace", WorkspaceTypes.DataDevelopmentWorkspace, NullLogger.Instance).IsSuccess.ShouldBeTrue();

    [Theory]
    [InlineData("DataDevelopmentWorkspace", "DataWorkspace")]
    [InlineData("DataWorkspace", "DataDevelopmentWorkspace")]
    public void AnUpdateThatStatesAnotherImplementationIsRefusedWithTheOneItHas(string stored, string stated)
    {
        var refused = WorkspaceLifecycleValidator.ValidateImplementationUnchanged("Quakes", stated, WorkspaceTypes.ByName(stored), NullLogger.Instance);

        refused.Code.ShouldBeOfType<WorkspaceImplementationChangeRefusedCode>();
        refused.CurrentMessage.ShouldNotBeNull().ShouldContain(stated);
        refused.CurrentMessage.ShouldContain(stored);
    }

    [Theory]
    [InlineData("DataDevelopmentWorkspace")]
    [InlineData("DataWorkspace")]
    public void BothResponsesCarryTheImplementationTheRowNames(string implementation)
    {
        var workspace = Workspace(implementation);

        WorkspaceResponseMapper.ToDetail(workspace, Ownership, NullLogger.Instance).Value.ShouldNotBeNull().Implementation.ShouldBe(implementation);
        WorkspaceResponseMapper.ToSummary(workspace, Ownership, NullLogger.Instance).Value.ShouldNotBeNull().Implementation.ShouldBe(implementation);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Sandbox")]
    [InlineData("Workspace")]
    public void ARowThatNamesNoRegisteredTypeIsRefusedOnEveryReadNotReadAsAnother(string? stored)
    {
        var workspace = Workspace(stored);

        WorkspaceResponseMapper.ToDetail(workspace, Ownership, NullLogger.Instance).Code.ShouldBeOfType<WorkspaceImplementationUnregisteredCode>();
        WorkspaceResponseMapper.ToSummary(workspace, Ownership, NullLogger.Instance).Code.ShouldBeOfType<WorkspaceImplementationUnregisteredCode>();
        WorkspaceTypeReader.Read(workspace, NullLogger.Instance).Code.ShouldBeOfType<WorkspaceImplementationUnregisteredCode>();
    }

    [Fact]
    public void ADevelopmentWorkspaceMayPromoteIntoADataWorkspaceAndNotTheOtherWayRound()
    {
        var development = WorkspaceTypes.DataDevelopmentWorkspace;
        var main = WorkspaceTypes.DataWorkspace;

        development.MayPromoteInto(main).ShouldBeTrue();
        main.MayPromoteInto(development).ShouldBeFalse();
        development.MayPromoteInto(development).ShouldBeFalse();
        main.MayPromoteInto(main).ShouldBeFalse();
    }

    [Fact]
    public void EachTypeStatesBothPromotionPropertiesAndTheDecisionIsTheirs()
    {
        WorkspaceTypes.DataWorkspace.HoldsDevelopmentWork.ShouldBeFalse();
        WorkspaceTypes.DataWorkspace.AcceptsPromotions.ShouldBeTrue();
        WorkspaceTypes.DataDevelopmentWorkspace.HoldsDevelopmentWork.ShouldBeTrue();
        WorkspaceTypes.DataDevelopmentWorkspace.AcceptsPromotions.ShouldBeFalse();
    }
}

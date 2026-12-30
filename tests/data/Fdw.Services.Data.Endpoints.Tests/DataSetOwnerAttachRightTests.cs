using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Clients.Models;
using Fdw.Services.Data.DataOwners;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>FDW-11065: an update that gives a data set to a workspace requires the right to attach it there, for a data set of any kind.</summary>
public sealed class DataSetOwnerAttachRightTests
{
    private static readonly Guid Present = Guid.NewGuid();
    private static readonly Guid Target = Guid.NewGuid();

    private readonly Mock<IWorkspaceConfigurationProvider> _workspaces = new(MockBehavior.Strict);
    private readonly Mock<IWorkspaceAccessPolicy> _access = new(MockBehavior.Strict);
    private readonly Mock<IWorkspaceResourceOwners> _holders = new(MockBehavior.Strict);

    private static IDataSetImplementationConfiguration Stored(string kind)
    {
        IDataSetImplementationConfiguration dataSet = string.Equals(kind, "Graph", StringComparison.Ordinal)
            ? new GraphDataSetConfiguration { Id = Guid.NewGuid(), Name = "Sales", Implementation = GraphDataSetConfiguration.ImplementationName }
            : new SimpleDataSetConfiguration { Id = Guid.NewGuid(), Name = "Sales", Implementation = SimpleDataSetConfiguration.ImplementationName };
        DataSetOwners.Set((IOwnedDataSetConfiguration)dataSet, new DataSetOwner("Workspace", Present));
        return dataSet;
    }

    // A caller who may add to the target workspace; what MayAttachDataSet answers is what differs from one test to the next.
    private void Workspaces(Guid dataSetId, Result attaches)
    {
        foreach (var id in new[] { Present, Target })
        {
            _workspaces.Setup(w => w.Get(id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IWorkspaceImplementationConfiguration>.Succeeded(new WorkspaceConfiguration { Id = id, Name = "Scouting" }));
        }

        _access.Setup(a => a.MayManageItems(It.IsAny<IWorkspaceImplementationConfiguration>(), "DataSet", It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        _access.Setup(a => a.MayView(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        _access.Setup(a => a.MayAddItems(It.IsAny<IWorkspaceImplementationConfiguration>(), "DataSet", It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        _access.Setup(a => a.MayAttachDataSet(It.Is<IWorkspaceImplementationConfiguration>(w => w.Id == Target), dataSetId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attaches);
        Held(dataSetId, Present);
    }

    // The workspaces that have an owning link to the data set.
    private void Held(Guid dataSetId, params Guid[] workspaces)
        => _holders.Setup(h => h.Owners("DataSet", dataSetId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<WorkspaceResourceOwner>>.Succeeded(
                [.. workspaces.Select(workspace => new WorkspaceResourceOwner(Guid.NewGuid(), dataSetId, workspace))]));

    // FDW-11068: a data set made with an owning workspace has its maker as the stored owner and the workspace's link beside it.
    private static IDataSetImplementationConfiguration OwnedByItsMaker(string kind)
    {
        var stored = Stored(kind);
        DataSetOwners.Set((IOwnedDataSetConfiguration)stored, new DataSetOwner("User", Guid.NewGuid()));
        return stored;
    }

    private void Manages(Guid workspace, Result answer)
        => _access.Setup(a => a.MayManageItems(It.Is<IWorkspaceImplementationConfiguration>(w => w.Id == workspace), "DataSet", It.IsAny<CancellationToken>())).ReturnsAsync(answer);

    private Task<Result> Update(IDataSetImplementationConfiguration stored, Guid owner)
    {
        var context = new Mock<IAuthenticationContext>(MockBehavior.Strict);
        context.SetupGet(c => c.UserId).Returns(Guid.NewGuid().ToString("D"));
        context.SetupGet(c => c.ActiveTenantId).Returns(Guid.NewGuid());
        var authentication = new Mock<IAuthenticationContextAccessor>(MockBehavior.Strict);
        authentication.SetupGet(a => a.Current).Returns(context.Object);
        var service = new DataSetOwnerService(
            NullLogger<DataSetOwnerService>.Instance, _workspaces.Object, _access.Object, Mock.Of<IUserNames>(MockBehavior.Strict), authentication.Object,
            Mock.Of<IOrganizationConfigurationProvider>(MockBehavior.Strict), _holders.Object);
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton<IDataSetOwnerChecks>(service).AddSingleton(service).BuildServiceProvider(),
        };

        return DataSetOwnerRequests.ApplyToUpdate(
            new DataSetOwnerPayload { Kind = "Workspace", Id = owner }, stored, http, NullLogger.Instance, TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("Simple")]
    [InlineData("Graph")]
    public async Task ACallerWithoutTheGrantCannotGiveTheDataSetToAnotherWorkspace(string kind)
    {
        var stored = Stored(kind);
        Workspaces(stored.Id, Failure.From(WorkspacesResultCodes.ByName("DataSetGrantNotPermitted"), NullLogger.Instance));

        var result = await Update(stored, Target);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(message => message.Code == "Workspaces-100004");
        stored.OwnerOrNone().ShouldBe(new DataSetOwner("Workspace", Present));
    }

    [Theory]
    [InlineData("Simple")]
    [InlineData("Graph")]
    public async Task AManagerWhoMayAttachToTheNewWorkspaceGivesTheDataSetToIt(string kind)
    {
        var stored = Stored(kind);
        Workspaces(stored.Id, Result.Succeeded());

        var result = await Update(stored, Target);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        stored.OwnerOrNone().ShouldBe(new DataSetOwner("Workspace", Target));
    }

    [Theory]
    [InlineData("Simple")]
    [InlineData("Graph")]
    public async Task AnUpdateThatStatesThePresentOwnerIsNotJudged(string kind)
    {
        var result = await Update(Stored(kind), Present);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _workspaces.VerifyNoOtherCalls();
        _access.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("Simple")]
    [InlineData("Graph")]
    public async Task AWorkspaceThatHoldsTheDataSetOnlyByItsLinkIsAskedBeforeTheLinkMoves(string kind)
    {
        var stored = OwnedByItsMaker(kind);
        Workspaces(stored.Id, Result.Succeeded());
        Manages(Present, Failure.From(WorkspacesResultCodes.ByName("DataSetGrantNotPermitted"), NullLogger.Instance));

        var result = await Update(stored, Target);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(message => message.Code == "Workspaces-100004");
        stored.OwnerOrNone()?.Kind.ShouldBe("User");
    }

    [Fact]
    public async Task AWorkspaceThatHoldsTheDataSetAndTheCallerCannotSeeIsNotNamedInTheRefusal()
    {
        var stored = OwnedByItsMaker("Simple");
        Workspaces(stored.Id, Result.Succeeded());
        Manages(Present, WorkspaceAccessRefusals.Absent<bool>("Scouting", NullLogger.Instance).PassUp());

        var result = await Update(stored, Target);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(message => message.Code == "DATA-101771");
        result.Messages.ShouldNotContain(message => message.Message.Contains("Scouting", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ADataSetHeldByTheNewWorkspaceAloneAsksNoOther()
    {
        var stored = OwnedByItsMaker("Simple");
        Workspaces(stored.Id, Result.Succeeded());
        Held(stored.Id, Target);

        var result = await Update(stored, Target);

        result.IsSuccess.ShouldBeTrue(result.CurrentMessage);
        _access.Verify(a => a.MayManageItems(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task LinksThatCannotBeReadRefuseTheUpdateWithTheReadsOwnCode()
    {
        var stored = OwnedByItsMaker("Simple");
        Workspaces(stored.Id, Result.Succeeded());
        _holders.Setup(h => h.Owners("DataSet", stored.Id, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage(MessageSeverity.Error, "the store refused the query", "FDW-90021")));

        var result = await Update(stored, Target);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(message => message.Code == "FDW-90021");
        stored.OwnerOrNone()?.Kind.ShouldBe("User");
    }
}

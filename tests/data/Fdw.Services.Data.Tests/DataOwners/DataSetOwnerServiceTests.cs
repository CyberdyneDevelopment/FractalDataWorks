using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.DataOwners;
using Fdw.Services.Data.Logging;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests.DataOwners;

/// <summary>FDW-8785: the owner a create or an update of a data set states is judged before anything is written.</summary>
public sealed class DataSetOwnerServiceTests
{
    private static readonly Guid Caller = Guid.NewGuid();

    private readonly Mock<IWorkspaceConfigurationProvider> _workspaces = new(MockBehavior.Strict);
    private readonly Mock<IWorkspaceAccessPolicy> _access = new(MockBehavior.Strict);
    private readonly Mock<IUserNames> _users = new(MockBehavior.Strict);

    private DataSetOwnerService Service(bool signedIn = true)
    {
        var context = new Mock<IAuthenticationContext>(MockBehavior.Strict);
        context.Setup(c => c.UserId).Returns(Caller.ToString("D"));
        var auth = new Mock<IAuthenticationContextAccessor>(MockBehavior.Strict);
        auth.SetupGet(a => a.Current).Returns(signedIn ? context.Object : null);
        return new DataSetOwnerService(NullLogger<DataSetOwnerService>.Instance, _workspaces.Object, _access.Object, _users.Object, auth.Object);
    }

    private void WorkspaceExists(Guid id)
        => _workspaces.Setup(w => w.Get(id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IWorkspaceImplementationConfiguration>.Success(new WorkspaceConfiguration { Id = id, Name = "Scouting" }));

    [Fact]
    public async Task AKindNoDataSetAcceptsIsRefusedWithTheOwnerKindCodeAndNothingIsRead()
    {
        var result = await Service().Check("Sales", new DataSetOwner("Group", Guid.NewGuid()), null, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(message => message.Code == "DATA-31687");
    }

    [Fact]
    public async Task AnOwnerWithNoIdIsRefusedAsNotFound()
    {
        var result = await Service().Check("Sales", new DataSetOwner("Organization", Guid.Empty), null, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(message => message.Code == "DATA-31688");
    }

    [Fact]
    public async Task AnOwnerThatIsTheStoredOneIsNotJudgedAgain()
    {
        var stored = new DataSetOwner("Workspace", Guid.NewGuid());

        var result = await Service().Check("Sales", stored with { }, stored, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        _workspaces.VerifyNoOtherCalls();
        _access.VerifyNoOtherCalls();
        _users.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AUserWithNoAccountIsRefusedWithTheUserNamesOwnMessage()
    {
        var user = Guid.NewGuid();
        _users.Setup(u => u.Get(user, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<string>.Failure(DataOptionRulesLog.OwnerNotFound(NullLogger.Instance, "User", user.ToString("D"))));

        var result = await Service().Check("Sales", DataSetOwner.OfUser(user), null, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(message => message.Code == "DATA-31688");
    }

    [Fact]
    public async Task AUserWithAnAccountPassesWithoutTouchingAWorkspace()
    {
        var user = Guid.NewGuid();
        _users.Setup(u => u.Get(user, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<string>.Success("ann"));

        var result = await Service().Check("Sales", DataSetOwner.OfUser(user), DataSetOwner.OfUser(Guid.NewGuid()), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        _workspaces.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AWorkspaceThatIsNotThereIsRefusedAsNotFound()
    {
        var workspace = Guid.NewGuid();
        _workspaces.Setup(w => w.Get(workspace, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IWorkspaceImplementationConfiguration>.Success(null!));

        var result = await Service().Check("Sales", new DataSetOwner("Workspace", workspace), null, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(message => message.Code == "DATA-31688");
    }

    // FDW-8952: a read that failed is the read's own failure, never an owner that is not there.
    [Fact]
    public async Task AWorkspaceWhoseReadFailsIsRefusedWithTheReadsOwnCodeAndNotAsNotFound()
    {
        var workspace = Guid.NewGuid();
        _workspaces.Setup(w => w.Get(workspace, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IWorkspaceImplementationConfiguration>.Failure(new GenericMessage(MessageSeverity.Error, "the store refused the query", "FDW-90021")));

        var result = await Service().Check("Sales", new DataSetOwner("Workspace", workspace), null, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(message => message.Code == "FDW-90021");
        result.Messages.ShouldNotContain(message => message.Code == "DATA-31688");
    }

    [Fact]
    public async Task AWorkspaceTheCallerCannotViewIsRefusedAsNotVisibleAndNoWriteIsAsked()
    {
        var workspace = Guid.NewGuid();
        WorkspaceExists(workspace);
        _access.Setup(a => a.MayView(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Failure(WorkspacesResultCodes.ByName("WorkspaceNotVisible"), NullLogger.Instance));

        var result = await Service().Check("Sales", new DataSetOwner("Workspace", workspace), null, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldContain(message => message.Code == "DATA-101682");
        _access.Verify(a => a.MayAddItems(It.IsAny<IWorkspaceImplementationConfiguration>(), "DataSet", It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AWorkspaceTheCallerMayViewButNotWriteIsRefusedWithThePolicysOwnCode()
    {
        var workspace = Guid.NewGuid();
        WorkspaceExists(workspace);
        _access.Setup(a => a.MayView(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        _access.Setup(a => a.MayAddItems(It.IsAny<IWorkspaceImplementationConfiguration>(), "DataSet", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Failure(WorkspacesResultCodes.ByName("WorkspaceNotVisible"), NullLogger.Instance));

        var result = await Service().Check("Sales", new DataSetOwner("Workspace", workspace), null, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldNotContain(message => message.Code == "DATA-101682");
    }

    [Fact]
    public async Task AWorkspaceTheCallerMayViewAndWritePasses()
    {
        var workspace = Guid.NewGuid();
        WorkspaceExists(workspace);
        _access.Setup(a => a.MayView(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        _access.Setup(a => a.MayAddItems(It.IsAny<IWorkspaceImplementationConfiguration>(), "DataSet", It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());

        var result = await Service().Check("Sales", new DataSetOwner("Workspace", workspace), null, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task AnOrganizationWithAnIdPassesWithNoLookup()
    {
        var result = await Service().Check("Sales", new DataSetOwner("Organization", Guid.NewGuid()), null, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        _workspaces.VerifyNoOtherCalls();
        _users.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ACallerThatCannotBeNamedIsRefusedWithOwnerUnresolved()
    {
        var result = await Service(signedIn: false).Check("Sales", new DataSetOwner("Organization", Guid.NewGuid()), null, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Messages.ShouldNotBeEmpty();
        _workspaces.VerifyNoOtherCalls();
    }
}

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;
using Fdw.Tests.Workspaces;

namespace Fdw.Services.Tests.Steps;

/// <summary>
/// The access steps of WorkspaceDocuments.feature (FDW-8981): the check every route of a workspace's documents makes, over the real access policy. A caller who cannot
/// view the workspace is told it is not there; one who can view it and may not write or read its rows is refused, not hidden from.
/// </summary>
[Binding]
internal sealed class WorkspaceDocumentAccessSteps
{
    private static readonly Guid CallerId = Guid.CreateVersion7();
    private IWorkspaceImplementationConfiguration? _workspace;

    [Given("the caller is a {string} of a private workspace")]
    public void GivenAMember(string role) =>
        _workspace = Workspace(new WorkspaceMemberConfiguration
        {
            Id = Guid.NewGuid(),
            Name = "User:" + CallerId,
            SubjectType = "User",
            SubjectId = CallerId,
            MemberRole = role,
            State = "Active",
        });

    [Given("the caller is no member of a private workspace")]
    public void GivenAStranger() => _workspace = Workspace();

    [Then("asking to write its documents is {word}")]
    public async Task ThenWrite(string expected) => Judge(expected, await Ask(write: true));

    [Then("asking to read its documents is {word}")]
    public async Task ThenRead(string expected) => Judge(expected, await Ask(write: false));

    [Then("asking to write its documents is answered as an absent workspace")]
    public async Task ThenWriteAbsent() => Absent(await Ask(write: true));

    [Then("asking to read its documents is answered as an absent workspace")]
    public async Task ThenReadAbsent() => Absent(await Ask(write: false));

    private static void Judge(string expected, IGenericResult asked)
    {
        if (expected == "allowed")
        {
            asked.IsSuccess.ShouldBeTrue(asked.CurrentMessage);
            return;
        }

        expected.ShouldBe("refused");
        asked.IsFailure.ShouldBeTrue("expected a refusal");
        WorkspaceAccessRefusals.Hides(asked).ShouldBeFalse("the caller can view the workspace, so it is refused, not told the workspace is not there");
    }

    private static void Absent(IGenericResult asked)
    {
        asked.IsFailure.ShouldBeTrue("expected the workspace to be hidden");
        WorkspaceAccessRefusals.Hides(asked).ShouldBeTrue();
    }

    private static IWorkspaceImplementationConfiguration Workspace(params WorkspaceMemberConfiguration[] members)
    {
        var workspace = new Mock<IWorkspaceImplementationConfiguration>();
        workspace.SetupGet(d => d.Id).Returns(Guid.NewGuid());
        workspace.SetupGet(d => d.Name).Returns("Quakes");
        workspace.SetupGet(d => d.OwnerUserId).Returns(Guid.NewGuid());
        workspace.SetupGet(d => d.Visibility).Returns("Private");
        workspace.SetupGet(d => d.Members).Returns(new List<WorkspaceMemberConfiguration>(members));
        return workspace.WithDataContents().Object;
    }

    private static WorkspaceAccessPolicy Policy()
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.UserId).Returns(CallerId.ToString());
        caller.SetupGet(c => c.Roles).Returns([]);
        caller.SetupGet(c => c.Permissions).Returns([]);
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(caller.Object);

        var roles = new Mock<IRoleConfigurationProvider>();
        roles.Setup(r => r.Get(It.IsAny<int>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IRoleImplementationConfiguration>>.Success([]));
        var dataSets = new Mock<IDataSetConfigurationProvider>();
        return new WorkspaceAccessPolicy(accessor.Object, roles.Object, dataSets.Object);
    }

    private async Task<IGenericResult> Ask(bool write)
    {
        var workspaces = new Mock<IWorkspaceConfigurationProvider>();
        workspaces.Setup(w => w.Get("Quakes", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IWorkspaceImplementationConfiguration>.Success(_workspace.ShouldNotBeNull()));
        var cancellationToken = TestContext.Current.CancellationToken;
        return write
            ? await WorkspaceDocumentAccess.ToAdd(workspaces.Object, Policy(), "Quakes", NullLogger.Instance, cancellationToken)
            : await WorkspaceDocumentAccess.ToRead(workspaces.Object, Policy(), "Quakes", NullLogger.Instance, cancellationToken);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Pipelines.Tests;

/// <summary>FDW-11040: a pipeline with two owning workspaces is changed only by who manages pipelines in both.</summary>
[Trait("Category", "Security")]
public sealed class PipelineChangeRightOwnersTests
{
    [Theory]
    [Trait("Priority", "P0")]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public async Task EveryOwningWorkspaceIsAsked(int managed, bool allowed)
    {
        var pipeline = Guid.CreateVersion7();
        var workspaces = new[] { Guid.CreateVersion7(), Guid.CreateVersion7() }.Select(Workspace).ToList();
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.ActiveTenantId).Returns(Guid.CreateVersion7());
        caller.SetupGet(c => c.Permissions).Returns([]);
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupProperty(a => a.Current, caller.Object);
        var owners = new Mock<IWorkspaceResourceOwners>();
        owners.Setup(o => o.Owners(It.IsAny<string>(), pipeline, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<WorkspaceResourceOwner>>.Succeeded(
                [.. workspaces.Select(workspace => new WorkspaceResourceOwner(Guid.CreateVersion7(), pipeline, workspace.Id))]));
        var provider = new Mock<IWorkspaceConfigurationProvider>();
        provider.Setup(w => w.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IWorkspaceImplementationConfiguration>>.Succeeded([.. workspaces]));
        var access = new Mock<IWorkspaceAccessPolicy>();
        access.Setup(a => a.MayManageItems(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IWorkspaceImplementationConfiguration workspace, string _, CancellationToken _) =>
                workspaces.Take(managed).Contains(workspace) ? Result.Succeeded() : Failure.From(new GenericMessage("not a manager of the workspace")));
        await using var services = new ServiceCollection()
            .AddSingleton(owners.Object).AddSingleton(provider.Object).AddSingleton(access.Object)
            .BuildServiceProvider();
        var right = new PipelineChangeRight(services.GetRequiredService<IServiceScopeFactory>(), accessor.Object);

        var judged = await right.MayChange(pipeline, "shared", ["Graph"], TestContext.Current.CancellationToken);

        judged.IsSuccess.ShouldBe(allowed, judged.CurrentMessage);
    }

    private static IWorkspaceImplementationConfiguration Workspace(Guid id)
    {
        var workspace = new Mock<IWorkspaceImplementationConfiguration>();
        workspace.SetupGet(w => w.Id).Returns(id);
        return workspace.Object;
    }
}

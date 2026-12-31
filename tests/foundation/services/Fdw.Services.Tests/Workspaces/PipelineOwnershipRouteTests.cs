using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Configuration;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Pipelines;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Endpoints;
using Fdw.Tests.Workspaces;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>FDW-11040: no route leaves a pipeline that is not interactive without a workspace.</summary>
[Collection(nameof(ServicesTestCollection))]
[Trait("Category", "Security")]
public sealed class PipelineOwnershipRouteTests
{
    private static readonly Guid Tenant = Guid.Parse("00000000-0000-0000-0000-000000011040");
    private static readonly Guid PipelineId = Guid.Parse("00000000-0000-0000-0000-000000011041");

    private readonly Mock<IWorkspaceConfigurationProvider> _workspaces = new();
    private readonly Mock<IWorkspaceAccessPolicy> _access = new();
    private readonly Mock<IWorkspaceChildRetirement> _retirement = new();
    private readonly Mock<IWorkspaceOwnedItemGate> _ownedItems = new();
    private readonly Mock<IAuthenticationContextAccessor> _accessor = new();
    private readonly WorkspaceResourceConfiguration _owned = new()
    {
        Id = Guid.CreateVersion7(), Name = "Nightly", ResourceType = "Pipeline", ResourceId = PipelineId, Relationship = "Owns",
    };

    public PipelineOwnershipRouteTests()
    {
        // The interactive type registers itself when its assembly is first used.
        RuntimeHelpers.RunModuleConstructor(typeof(InteractivePipelineType).Module.ModuleHandle);
        _access.SetReturnsDefault(Task.FromResult<Result>(Result.Succeeded()));
        _access.Setup(a => a.ManagesAsMember(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<bool>.Succeeded(false));
        _retirement.SetReturnsDefault(Task.FromResult<Result>(Result.Succeeded()));
        _ownedItems.Setup(g => g.Release(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<IReadOnlyList<WorkspaceResourceConfiguration>>(),
                It.IsAny<Func<CancellationToken, Task<Result>>>(), It.IsAny<CancellationToken>()))
            .Returns((IWorkspaceImplementationConfiguration _, IReadOnlyList<WorkspaceResourceConfiguration> _, Func<CancellationToken, Task<Result>> change, CancellationToken token)
                => change(token));
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task DetachingTheOwnershipOfAPipelineIsRefusedAndNothingIsRetired()
    {
        var route = Detaching("Graph");

        await route.HandleAsync(new DetachWorkspaceResourceRequest { Name = "Quakes", ResourceAttachmentId = _owned.Id }, TestContext.Current.CancellationToken);

        route.HttpContext.Response.StatusCode.ShouldBe(400);
        _retirement.VerifyNoOtherCalls();
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task DetachingTheOwnershipOfAnInteractivePipelineIsAllowed()
    {
        var route = Detaching("Interactive");

        await route.HandleAsync(new DetachWorkspaceResourceRequest { Name = "Quakes", ResourceAttachmentId = _owned.Id }, TestContext.Current.CancellationToken);

        route.HttpContext.Response.StatusCode.ShouldBe(204);
        _retirement.Verify(r => r.DetachResource(It.IsAny<IWorkspaceImplementationConfiguration>(), _owned, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    public async Task DeletingAWorkspaceThatOwnsAPipelineIsRefused()
    {
        var deleted = await Deleting("Graph").Remove(new WorkspaceNameRequest { Name = "Quakes" }, TestContext.Current.CancellationToken);

        deleted.IsFailure.ShouldBeTrue();
        var (status, problem) = ResultHttpStatusMapper.Map(deleted, new DefaultHttpContext());
        status.ShouldBe(400, deleted.CurrentMessage);
        problem.Detail.ShouldNotBeNull().ShouldContain("Nightly");
        _workspaces.Verify(w => w.Delete(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task DeletingAWorkspaceThatOwnsOnlyAnInteractivePipelineReachesTheDelete()
    {
        await Deleting("Interactive").Remove(new WorkspaceNameRequest { Name = "Quakes" }, TestContext.Current.CancellationToken);

        _workspaces.Verify(w => w.Delete(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("workspaces:write", false)]
    [Trait("Priority", "P0")]
    public async Task OnlyAHolderOfWorkspacesWriteGivesAPipelineNobodyOwnsAnOwner(string? permission, bool refused)
    {
        var endpoint = Attaching(permission, []);

        var attached = await endpoint.Attach("Quakes", "Pipeline", PipelineId, "Owns");

        attached.IsSuccess.ShouldBeFalse();
        (ResultHttpStatusMapper.Map(attached, new DefaultHttpContext()).StatusCode == StatusCodes.Status403Forbidden).ShouldBe(refused, attached.CurrentMessage);
    }

    private Mock<IWorkspaceImplementationConfiguration> Workspace(List<WorkspaceResourceConfiguration> resources)
    {
        var workspace = new Mock<IWorkspaceImplementationConfiguration>().WithDataContents();
        workspace.SetupGet(w => w.Id).Returns(Guid.CreateVersion7());
        workspace.SetupGet(w => w.Name).Returns("Quakes");
        workspace.SetupGet(w => w.TenantId).Returns(Tenant);
        workspace.SetupGet(w => w.OrganizationId).Returns(Guid.CreateVersion7());
        workspace.SetupGet(w => w.Resources).Returns(resources);
        _workspaces.Setup(w => w.Get("Quakes", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IWorkspaceImplementationConfiguration>.Succeeded(workspace.Object));
        _workspaces.Setup(w => w.Delete(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        return workspace;
    }

    // The keeper a host registers, over a pipeline of the stated type.
    private PipelineOwnershipKeeper Keeper(string implementation)
    {
        var pipelines = new Mock<IDomainRecordProvider<DomainConfiguration>>();
        var record = new PipelineDomainConfiguration { Id = PipelineId, Name = "Nightly", Implementation = implementation };
        pipelines.Setup(p => p.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<DomainConfiguration>>.Succeeded([record]));
        return new PipelineOwnershipKeeper(pipelines.Object, _accessor.Object);
    }

    private DetachRoute Detaching(string implementation)
    {
        Workspace([_owned]);
        var keeper = Keeper(implementation);
        return Factory.Create<DetachRoute>(
            context => context.AddTestServices(services => services
                .AddSingleton<IWorkspaceOwnershipKeeper>(keeper).AddSingleton(_retirement.Object).AddSingleton(_ownedItems.Object).AddLogging()),
            _workspaces.Object, _access.Object, NullLogger<DetachWorkspaceResourceEndpointBase>.Instance);
    }

    private DeleteRoute Deleting(string implementation)
    {
        var workspace = Workspace([_owned]);
        var keeper = Keeper(implementation);
        var organizations = new Mock<IOrganizationConfigurationProvider>();
        organizations.Setup(o => o.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IOrganizationImplementationConfiguration>.Succeeded(
                Mock.Of<IOrganizationImplementationConfiguration>()));
        // The retiring of variations comes after the delete judged here; its read answers a failure and ends there.
        var variations = new Mock<IDataSetVariationConfigurationProvider>();
        variations.Setup(v => v.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("the variations are not read in this test")));
        return Factory.Create<DeleteRoute>(
            context => context.AddTestServices(services => services
                .AddSingleton<IWorkspaceOwnershipKeeper>(keeper).AddSingleton(organizations.Object).AddSingleton(_ownedItems.Object)
                .AddSingleton(Mock.Of<IWorkspacePermissions>()).AddLogging()),
            NullLogger<DeleteWorkspaceEndpointBase>.Instance, _workspaces.Object, _access.Object, variations.Object);
    }

    private AttachRoute Attaching(string? permission, List<WorkspaceResourceConfiguration> resources)
    {
        Workspace(resources);
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.UserId).Returns(Guid.CreateVersion7().ToString("D"));
        caller.SetupGet(c => c.ActiveTenantId).Returns(Tenant);
        caller.SetupGet(c => c.Permissions).Returns(permission is null ? [] : [permission]);
        _accessor.Setup(a => a.Current).Returns(caller.Object);
        var owners = new Mock<IWorkspaceResourceOwners>();
        owners.Setup(o => o.Owners(It.IsAny<string>(), It.IsAny<Guid>(), Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<WorkspaceResourceOwner>>.Succeeded([]));
        // The label is read after the owners: its failure ends an attach the keeper let through.
        var labels = new Mock<IWorkspaceSubjectLabels>();
        labels.Setup(l => l.Of(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("the label is not read in this test")));
        return new AttachRoute(
            _workspaces.Object, _access.Object, labels.Object, _accessor.Object, Mock.Of<IConfigurationPlacement>(), owners.Object, [Keeper("Graph")]);
    }

    private sealed class DetachRoute(
        IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access, Microsoft.Extensions.Logging.ILogger<DetachWorkspaceResourceEndpointBase> logger)
        : DetachWorkspaceResourceEndpointBase(workspaces, access, logger);

    private sealed class DeleteRoute(
        Microsoft.Extensions.Logging.ILogger<DeleteWorkspaceEndpointBase> logger, IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access,
        IDataSetVariationConfigurationProvider variations)
        : DeleteWorkspaceEndpointBase(logger, workspaces, access, variations)
    {
        public Task<Result> Remove(WorkspaceNameRequest request, CancellationToken ct) => Delete(request, ct);
    }

    private sealed class AttachRoute(
        IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access, IWorkspaceSubjectLabels labels, IAuthenticationContextAccessor authContext,
        IConfigurationPlacement placement, IWorkspaceResourceOwners owners, IEnumerable<IWorkspaceOwnershipKeeper> keepers)
        : AttachWorkspaceResourceEndpointBase(
            NullLogger<AttachWorkspaceResourceEndpointBase>.Instance, workspaces, access, labels, authContext, placement, owners, keepers)
    {
        public Task<Result<WorkspaceMapNodeDto>> Attach(string workspace, string kind, Guid resourceId, string relationship)
            => Create(new AttachWorkspaceResourceRequest { Name = workspace, ResourceType = kind, ResourceId = resourceId, Relationship = relationship }, CancellationToken.None);
    }
}

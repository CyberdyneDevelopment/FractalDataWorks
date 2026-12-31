using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Endpoints;
using Fdw.Web.RestEndpoints.ApiReference;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// FDW-6830: a workspace access check or read that was cancelled is neither a refusal (read as "no" or "absent") nor a failure; the
/// workspace endpoints pass it up whole and answer the HTTP cancel (499). One endpoint per family of the seven that read
/// <see cref="WorkspaceAccessRefusals.IsRefusal(Fdw.Results.Result)"/> is covered: the create endpoints' existence check (add a member, attach a resource, ask to
/// join, create a variation), the delete endpoint's, the page's per-item admission, the data-set workspace list, the readiness read, the map
/// scope and the reference document.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class WorkspaceEndpointCancelTests
{
    private const int CancelledStatus = 499;

    private static readonly Guid DataSetId = Guid.Parse("dddddddd-0000-0000-0000-0000000000d1");
    private static readonly Guid CallerId = Guid.Parse("0a1b2c3d-0000-0000-0000-00000000000a");

    private static readonly WorkspaceConfiguration Quakes = new()
    {
        Id = Guid.Parse("bbbbbbbb-0000-0000-0000-0000000000b1"),
        Name = "Quakes",
        Resources = [new WorkspaceResourceConfiguration { Name = "Events", ResourceType = "DataSet", ResourceId = DataSetId }],
    };

    private static Result Cancelled() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult();

    private static Result<T> Cancelled<T>() => Fdw.Results.Cancelled.From(ResultsResultCodes.ByName("Cancelled")).ToResult<T>();

    private static Mock<IWorkspaceConfigurationProvider> Holding(IWorkspaceImplementationConfiguration workspace)
    {
        var workspaces = new Mock<IWorkspaceConfigurationProvider>(MockBehavior.Strict);
        workspaces.Setup(p => p.Get("Quakes", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IWorkspaceImplementationConfiguration>.Succeeded(workspace));
        return workspaces;
    }

    private static Mock<IAuthenticationContextAccessor> NoCaller() => new(MockBehavior.Strict);

    private static Mock<IAuthenticationContextAccessor> SignedInCaller()
    {
        var context = new Mock<IAuthenticationContext>();
        context.SetupGet(c => c.UserId).Returns(CallerId.ToString());
        var accessor = new Mock<IAuthenticationContextAccessor>(MockBehavior.Strict);
        accessor.SetupGet(a => a.Current).Returns(context.Object);
        return accessor;
    }

    private static async IAsyncEnumerable<DataSetVariationDomainConfiguration> NoVariations()
    {
        await Task.CompletedTask;
        yield break;
    }

    // ----- The create endpoints' existence check (CheckExists asks the access policy before a conflict is reported) -----

    private sealed class AddMember(IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access, IAuthenticationContextAccessor authContext)
        : AddWorkspaceMemberEndpointBase(NullLogger<AddWorkspaceMemberEndpointBase>.Instance, workspaces, access, authContext);

    [Fact]
    public async Task AddingAMemberWhoseManageCheckWasCancelledAnswersCancelled()
    {
        var access = new Mock<IWorkspaceAccessPolicy>(MockBehavior.Strict);
        access.Setup(a => a.MayManageMembers(Quakes, It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled());
        var endpoint = Factory.Create<AddMember>(Holding(Quakes).Object, access.Object, NoCaller().Object);

        await endpoint.HandleAsync(
            new AddWorkspaceMemberRequest { Name = "Quakes", SubjectType = "User", SubjectId = CallerId, MemberRole = "Editor" },
            CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    private sealed class AttachResource(
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IDataSetConfigurationProvider dataSets,
        IDataSetVariationConfigurationProvider variations,
        IAuthenticationContextAccessor authContext)
        : AttachWorkspaceResourceEndpointBase(NullLogger<AttachWorkspaceResourceEndpointBase>.Instance, workspaces, access, dataSets, variations, authContext);

    [Fact]
    public async Task AttachingAResourceWhoseWriteCheckWasCancelledAnswersCancelled()
    {
        var access = new Mock<IWorkspaceAccessPolicy>(MockBehavior.Strict);
        access.Setup(a => a.MayAddItems(Quakes, "DataSet", It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled());
        var endpoint = Factory.Create<AttachResource>(
            Holding(Quakes).Object,
            access.Object,
            new Mock<IDataSetConfigurationProvider>(MockBehavior.Strict).Object,
            new Mock<IDataSetVariationConfigurationProvider>(MockBehavior.Strict).Object,
            NoCaller().Object);

        await endpoint.HandleAsync(
            new AttachWorkspaceResourceRequest { Name = "Quakes", ResourceType = "DataSet", ResourceId = DataSetId, Relationship = "Uses" },
            CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    private sealed class RequestMembership(IWorkspaceConfigurationProvider workspaces, IAuthenticationContextAccessor authContext, IWorkspaceAccessPolicy access)
        : RequestWorkspaceMembershipEndpointBase(NullLogger<RequestWorkspaceMembershipEndpointBase>.Instance, workspaces, authContext, access);

    [Fact]
    public async Task AskingToJoinAWorkspaceWhoseSeeCheckWasCancelledAnswersCancelled()
    {
        var access = new Mock<IWorkspaceAccessPolicy>(MockBehavior.Strict);
        access.Setup(a => a.MaySee(Quakes, It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled());
        var endpoint = Factory.Create<RequestMembership>(Holding(Quakes).Object, SignedInCaller().Object, access.Object);

        await endpoint.HandleAsync(new RequestWorkspaceMembershipRequest { Name = "Quakes", RequestedRole = "Viewer" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    private sealed class CreateVariation(
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IDataSetConfigurationProvider dataSets,
        IDataSetVariationConfigurationProvider variations)
        : CreateDataSetVariationEndpointBase(NullLogger<CreateDataSetVariationEndpointBase>.Instance, workspaces, access, dataSets, variations);

    [Fact]
    public async Task CreatingAVariationWhoseWriteCheckWasCancelledAnswersCancelled()
    {
        var access = new Mock<IWorkspaceAccessPolicy>(MockBehavior.Strict);
        access.Setup(a => a.MayAddItems(Quakes, "DataSet", It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled());
        var endpoint = Factory.Create<CreateVariation>(
            Holding(Quakes).Object,
            access.Object,
            new Mock<IDataSetConfigurationProvider>(MockBehavior.Strict).Object,
            new Mock<IDataSetVariationConfigurationProvider>(MockBehavior.Strict).Object);

        await endpoint.HandleAsync(
            new CreateDataSetVariationRequest { WorkspaceName = "Quakes", Name = "west", BaseDataSetName = "Events" },
            CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    // ----- The delete endpoint's existence check -----

    private sealed class DeleteVariation(
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IDataSetVariationConfigurationProvider variations)
        : DeleteDataSetVariationEndpointBase(NullLogger<DeleteDataSetVariationEndpointBase>.Instance, workspaces, access, variations);

    [Fact]
    public async Task DeletingAVariationWhoseWriteCheckWasCancelledAnswersCancelledNotFound()
    {
        var access = new Mock<IWorkspaceAccessPolicy>(MockBehavior.Strict);
        access.Setup(a => a.MayManageItems(Quakes, "DataSet", It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled());
        var endpoint = Factory.Create<DeleteVariation>(
            Holding(Quakes).Object,
            access.Object,
            new Mock<IDataSetVariationConfigurationProvider>(MockBehavior.Strict).Object);

        await endpoint.HandleAsync(new DeleteDataSetVariationRequest { WorkspaceName = "Quakes", Name = "west" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    // ----- The workspace page's per-item admission (ListWorkspacesEndpointBase.Admits) -----

    private sealed class ListWorkspaces(IWorkspaceConfigurationProvider provider, IWorkspaceAccessPolicy access)
        : ListWorkspacesEndpointBase(NullLogger<ListWorkspacesEndpointBase>.Instance, provider, access)
    {
        public ValueTask<Result<bool>> Admit(IWorkspaceImplementationConfiguration workspace, CancellationToken ct) => Admits(workspace, ct);
    }

    [Fact]
    public async Task AListedWorkspaceWhoseViewCheckWasCancelledPassesUpAndIsNotLeftOut()
    {
        var access = new Mock<IWorkspaceAccessPolicy>(MockBehavior.Strict);
        access.Setup(a => a.MayView(Quakes, It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled());
        var endpoint = Factory.Create<ListWorkspaces>(new Mock<IWorkspaceConfigurationProvider>(MockBehavior.Strict).Object, access.Object);

        var admitted = await endpoint.Admit(Quakes, CancellationToken.None);

        admitted.IsFailure.ShouldBeFalse();
        admitted.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    // ----- The workspaces a data set is attached to (ListDataSetWorkspacesEndpointBase.Row) -----

    private sealed class ListDataSetWorkspaces(
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IDataSetConfigurationProvider dataSets,
        IDataSetVariationConfigurationProvider variations)
        : ListDataSetWorkspacesEndpointBase(NullLogger<ListDataSetWorkspacesEndpointBase>.Instance, workspaces, access, dataSets, variations);

    private static ListDataSetWorkspaces DataSetWorkspacesWith(Mock<IWorkspaceAccessPolicy> access)
    {
        var dataSet = new Mock<IDataSetImplementationConfiguration>();
        dataSet.SetupGet(d => d.Id).Returns(DataSetId);
        var dataSets = new Mock<IDataSetConfigurationProvider>(MockBehavior.Strict);
        dataSets.Setup(p => p.Get("Events", It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataSetImplementationConfiguration>.Succeeded(dataSet.Object));
        var workspaces = new Mock<IWorkspaceConfigurationProvider>(MockBehavior.Strict);
        workspaces.Setup(p => p.Get(It.IsAny<int>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IWorkspaceImplementationConfiguration>>.Succeeded([Quakes]));
        var variations = new Mock<IDataSetVariationConfigurationProvider>(MockBehavior.Strict);
        variations.Setup(p => p.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<ConfigurationPage<DataSetVariationDomainConfiguration>>.Succeeded(new ConfigurationPage<DataSetVariationDomainConfiguration>(0, 0, false, _ => NoVariations())));
        return Factory.Create<ListDataSetWorkspaces>(workspaces.Object, access.Object, dataSets.Object, variations.Object);
    }

    [Fact]
    public async Task ListingTheWorkspacesOfADataSetWhoseAccessCheckWasCancelledAnswersCancelledNotAShorterList()
    {
        var access = new Mock<IWorkspaceAccessPolicy>(MockBehavior.Strict);
        access.Setup(a => a.ItemAccess(Quakes, It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<WorkspaceItemAccess>());
        var endpoint = DataSetWorkspacesWith(access);

        await endpoint.HandleAsync(new DataSetWorkspacesRequest { DataSetName = "Events" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    // ----- The readiness read (a data set whose read was cancelled is not a blocking one) -----

    private sealed class Readiness(IWorkspaceConfigurationProvider workspaces, IDataSetConfigurationProvider dataSets, IWorkspaceAccessPolicy access)
        : GetWorkspaceReadinessEndpointBase(NullLogger<GetWorkspaceReadinessEndpointBase>.Instance, workspaces, dataSets, access);

    [Fact]
    public async Task ReadinessOfAWorkspaceWhoseDataSetReadWasCancelledAnswersCancelledNotBlocked()
    {
        var access = new Mock<IWorkspaceAccessPolicy>(MockBehavior.Strict);
        access.Setup(a => a.MayViewItems(Quakes, "DataSet", It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        var dataSets = new Mock<IDataSetConfigurationProvider>(MockBehavior.Strict);
        dataSets.Setup(p => p.Get(DataSetId, It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled<IDataSetImplementationConfiguration>());
        var endpoint = Factory.Create<Readiness>(Holding(Quakes).Object, dataSets.Object, access.Object);

        await endpoint.HandleAsync(new WorkspaceNameRequest { Name = "Quakes" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(CancelledStatus);
    }

    // ----- The map scope (MapScopeSelector.Workspace: only a refusal of write is "may not change") -----

    [Fact]
    public async Task ASelectedWorkspaceWhoseWriteCheckWasCancelledPassesUpAndIsNotReadOnly()
    {
        var access = new Mock<IWorkspaceAccessPolicy>(MockBehavior.Strict);
        access.Setup(a => a.ItemAccess(Quakes, It.IsAny<CancellationToken>())).ReturnsAsync(Result<WorkspaceItemAccess>.Succeeded(WorkspaceItemAccess.None));
        access.Setup(a => a.MayWrite(Quakes, It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled());
        var scopes = new MapScopeSelector(Holding(Quakes).Object, access.Object, NullLogger<MapScopeSelector>.Instance);

        var selected = await scopes.Select("Quakes", null, TestContext.Current.CancellationToken);

        selected.IsFailure.ShouldBeFalse();
        selected.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }

    // ----- The reference document (WorkspaceReferenceDocumentEndpointBase.Filter) -----

    private sealed class ReferenceDocument(
        ISystemRoleConfiguration systemRoles,
        IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access,
        IWorkspaceReadService readService)
        : WorkspaceReferenceDocumentEndpointBase(
            NullLogger<ApiReferenceDocumentEndpointBase<WorkspaceReferenceRequest>>.Instance, systemRoles, workspaces, access, readService)
    {
        protected override string DocumentName => "WorkspaceReference";

        // Why the document and the caller are null: the filter decides on the workspace's read check first and touches neither before it answers.
        public Task<Result> Filtered(string workspaceName, CancellationToken ct)
            => Filter(null!, null!, new WorkspaceReferenceRequest { WorkspaceName = workspaceName }, ct);
    }

    [Fact]
    public async Task AReferenceDocumentWhoseReadCheckWasCancelledPassesUpAndIsNotAnUnreadableWorkspace()
    {
        var access = new Mock<IWorkspaceAccessPolicy>(MockBehavior.Strict);
        access.Setup(a => a.MayReadItems(Quakes, "DataSet", It.IsAny<CancellationToken>())).ReturnsAsync(Cancelled());
        var endpoint = new ReferenceDocument(
            new Mock<ISystemRoleConfiguration>(MockBehavior.Strict).Object,
            Holding(Quakes).Object,
            access.Object,
            new Mock<IWorkspaceReadService>(MockBehavior.Strict).Object);

        var filtered = await endpoint.Filtered("Quakes", TestContext.Current.CancellationToken);

        filtered.IsFailure.ShouldBeFalse();
        filtered.ResultCode().ShouldBe(CancelledResult.ResultCode);
    }
}

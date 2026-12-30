using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Endpoints;
using Fdw.Web.RestEndpoints.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Services.Data.Endpoints.Tests.Bindings;

/// <summary>The routes a scenario drives, each made over the same services (FDW-8121).</summary>
public sealed class OwnedWorkspaceRoutes(
    Action<DefaultHttpContext> context, IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access, IAuthenticationContextAccessor accessor,
    IDataStoreItemOwnership ownership)
{
    /// <summary>Gets the ownership decision the routes ask.</summary>
    public IDataStoreItemOwnership Ownership => ownership;

    public AssignRoute Assigning() => Factory.Create<AssignRoute>(context, ownership);

    public DetachRoute Detaching() =>
        Factory.Create<DetachRoute>(context, workspaces, access, NullLogger<DetachWorkspaceResourceEndpointBase>.Instance);

    public UpdateRoute Updating() =>
        Factory.Create<UpdateRoute>(context, NullLogger<UpdateWorkspaceEndpointBase>.Instance, workspaces, access);

    public ReadRoute Reading() =>
        Factory.Create<ReadRoute>(context, NullLogger<GetWorkspaceEndpointBase>.Instance, workspaces, access);

    public CreateRoute Creating() =>
        Factory.Create<CreateRoute>(context, NullLogger<CreateWorkspaceEndpointBase>.Instance, workspaces, accessor);

    public ListRoute Listing() =>
        Factory.Create<ListRoute>(context, NullLogger<ListWorkspacesEndpointBase>.Instance, workspaces, access);

    public DeleteRoute Deleting()
    {
        // The retiring of a deleted workspace's variations comes after the delete this scenario judges; its read answers a failure and ends there.
        var variations = new Mock<IDataSetVariationConfigurationProvider>();
        variations.Setup(v => v.Get(It.IsAny<DomainQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(DataStoreItemOwnershipLog<OwnedWorkspaceRoutes>.StoreNotFound(NullLogger<OwnedWorkspaceRoutes>.Instance, "variations")));
        return Factory.Create<DeleteRoute>(context, NullLogger<DeleteWorkspaceEndpointBase>.Instance, workspaces, access, variations.Object);
    }

    public AddMemberRoute Adding() =>
        Factory.Create<AddMemberRoute>(context, NullLogger<AddWorkspaceMemberEndpointBase>.Instance, workspaces, access, accessor);

    public ChangeRoleRoute Raising() =>
        Factory.Create<ChangeRoleRoute>(context, NullLogger<UpdateWorkspaceMemberRoleEndpointBase>.Instance, workspaces, access);

    public ApproveRoute Approving() =>
        Factory.Create<ApproveRoute>(context, workspaces, access, accessor, NullLogger<ApproveWorkspaceMembershipRequestEndpointBase>.Instance);

    public DenyRoute Denying() =>
        Factory.Create<DenyRoute>(context, workspaces, access, accessor, NullLogger<DenyWorkspaceMembershipRequestEndpointBase>.Instance);

    public AskRoute Asking() =>
        Factory.Create<AskRoute>(context, NullLogger<RequestWorkspaceMembershipEndpointBase>.Instance, workspaces, accessor, access);

    public RequestsRoute ListingRequests() =>
        Factory.Create<RequestsRoute>(context, NullLogger<ListWorkspaceMembershipRequestsEndpointBase>.Instance, workspaces, access);

    public sealed class AssignRoute(IDataStoreItemOwnership ownership)
        : AssignDataStoreItemOwnerEndpointBase<AssignDataStoreItemOwnerRequest>(ownership)
    {
        protected override string Route => "/datastores/{Name}/paths/{PathName}/owner";

        protected override DataStoreItemAddress Address(AssignDataStoreItemOwnerRequest req) => new(req.Name, req.PathName, null);
    }

    public sealed class DetachRoute(
        IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access, Microsoft.Extensions.Logging.ILogger<DetachWorkspaceResourceEndpointBase> logger)
        : DetachWorkspaceResourceEndpointBase(workspaces, access, logger);

    public sealed class UpdateRoute(
        Microsoft.Extensions.Logging.ILogger<UpdateWorkspaceEndpointBase> logger, IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access)
        : UpdateWorkspaceEndpointBase(logger, workspaces, access)
    {
        // The route finds the workspace first and changes it second, as its base does: a row that records no registered kind ends it before anything is saved.
        public async Task<Result<WorkspaceDetailResponse>> Change(UpdateWorkspaceRequest request, CancellationToken ct)
        {
            var found = await FindForUpdate(request, ct);
            return found.HasSucceeded(out var foundValue) && foundValue is not null ? await Update(request, foundValue, ct) : found.PassUp<WorkspaceDetailResponse>();
        }
    }

    public sealed class ReadRoute(
        Microsoft.Extensions.Logging.ILogger<GetWorkspaceEndpointBase> logger, IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access)
        : GetWorkspaceEndpointBase(logger, workspaces, access)
    {
        // What the route answers; none for a workspace it answers 404 for.
        public Task<Result<WorkspaceDetailResponse?>> Read(WorkspaceNameRequest request, CancellationToken ct) => FindByIdentifier(request, ct);
    }

    public sealed class CreateRoute(
        Microsoft.Extensions.Logging.ILogger<CreateWorkspaceEndpointBase> logger, IWorkspaceConfigurationProvider workspaces,
        IAuthenticationContextAccessor accessor)
        : CreateWorkspaceEndpointBase(logger, workspaces, accessor)
    {
        // The step the route makes once the name is known to be free: the lifecycle is judged, the workspace saved and read back.
        public Task<Result<WorkspaceDetailResponse>> Make(CreateWorkspaceRequest request, CancellationToken ct) => Create(request, ct);
    }

    public sealed class ListRoute(
        Microsoft.Extensions.Logging.ILogger<ListWorkspacesEndpointBase> logger, IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access)
        : ListWorkspacesEndpointBase(logger, workspaces, access)
    {
        // The page the route loads, and the workspaces of it the route admits: a name that is not a kind ends it before any page is read.
        public async Task<Result<IReadOnlyList<string>>> Names(CancellationToken ct)
        {
            var page = await LoadPage(new PaginatedListRequest { Skip = 0, Take = 50 }, ct);
            if (!page.HasSucceeded(out var pageValue)) return page.PassUp<IReadOnlyList<string>>();

            List<string> names = [];
            await foreach (var item in pageValue!.Items.WithCancellation(ct))
            {
                var admitted = await Admits(item, ct);
                if (!admitted.HasSucceeded(out var admittedValue)) return admitted.PassUp<IReadOnlyList<string>>();
                if (admittedValue) names.Add(item.Name);
            }

            return Result<IReadOnlyList<string>>.Succeeded(names);
        }
    }

    public sealed class DeleteRoute(
        Microsoft.Extensions.Logging.ILogger<DeleteWorkspaceEndpointBase> logger, IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access,
        IDataSetVariationConfigurationProvider variations)
        : DeleteWorkspaceEndpointBase(logger, workspaces, access, variations)
    {
        public Task Remove(WorkspaceNameRequest request, CancellationToken ct) => Delete(request, ct);
    }

    public sealed class AddMemberRoute(
        Microsoft.Extensions.Logging.ILogger<AddWorkspaceMemberEndpointBase> logger, IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access,
        IAuthenticationContextAccessor accessor)
        : AddWorkspaceMemberEndpointBase(logger, workspaces, access, accessor)
    {
        public Task Add(AddWorkspaceMemberRequest request, CancellationToken ct) => Create(request, ct);
    }

    public sealed class ChangeRoleRoute(
        Microsoft.Extensions.Logging.ILogger<UpdateWorkspaceMemberRoleEndpointBase> logger, IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access)
        : UpdateWorkspaceMemberRoleEndpointBase(logger, workspaces, access)
    {
        // The route finds the member first and changes it second, as its base does.
        public async Task Raise(UpdateWorkspaceMemberRoleRequest request, CancellationToken ct)
        {
            var found = await FindForUpdate(request, ct);
            if (found.HasSucceeded(out var foundValue) && foundValue is { } member) await Update(request, member, ct);
        }
    }

    public sealed class ApproveRoute(
        IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access, IAuthenticationContextAccessor accessor,
        Microsoft.Extensions.Logging.ILogger<ApproveWorkspaceMembershipRequestEndpointBase> logger)
        : ApproveWorkspaceMembershipRequestEndpointBase(workspaces, access, accessor, logger);

    public sealed class DenyRoute(
        IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access, IAuthenticationContextAccessor accessor,
        Microsoft.Extensions.Logging.ILogger<DenyWorkspaceMembershipRequestEndpointBase> logger)
        : DenyWorkspaceMembershipRequestEndpointBase(workspaces, access, accessor, logger);

    public sealed class AskRoute(
        Microsoft.Extensions.Logging.ILogger<RequestWorkspaceMembershipEndpointBase> logger, IWorkspaceConfigurationProvider workspaces,
        IAuthenticationContextAccessor accessor, IWorkspaceAccessPolicy access)
        : RequestWorkspaceMembershipEndpointBase(logger, workspaces, accessor, access)
    {
        public Task<Result<WorkspaceMembershipRequestDto>> Ask(RequestWorkspaceMembershipRequest request, CancellationToken ct) => Create(request, ct);
    }

    public sealed class RequestsRoute(
        Microsoft.Extensions.Logging.ILogger<ListWorkspaceMembershipRequestsEndpointBase> logger, IWorkspaceConfigurationProvider workspaces,
        IWorkspaceAccessPolicy access)
        : ListWorkspaceMembershipRequestsEndpointBase(logger, workspaces, access)
    {
        public Task<Result<List<WorkspaceMembershipRequestDto>>> Requests(WorkspaceNameRequest request, CancellationToken ct) => LoadItems(request, ct);
    }
}
